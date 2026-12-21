// ChartBridge: the tick file to The Desk (the Sunday 11-01 build, NQ only until 0.8.0), for NinjaTrader 8.
// Anthony's decisions of 2026-10-29: one NQ tick file per session is the only market data kept; everything is built from it (1
// second bars, 1 minute bars, the evening profile tape, the master day); MNQ trades take their bars from NQ's ticks. That release
// added; it retired nothing (the 1-minute request, the evening profile export and the 1 second pull stayed). 0.6.15 retires the 1
// second pull (Anthony 2026-11-03: "build everything from the ticks"); this file is unchanged by it (comments only).
//
// ON with "bars = on"; "tickFile = off" in config.txt turns only it off. "tickFileMaxMB = 2048" bounds the
// ticks folder.
// 0.8.0 (Anthony 2026-12-08, Bot-Lab plan item 13d): "tickFileRoots = NQ, ES" names the roots whose trades are captured (default NQ
// only: a PC that sets nothing captures exactly what it did before). Every file is keyed by session and contract, so each contract
// has its own raw file, cuts, chunks and final pull; a chunk's and a day part's "root" is the contract's own (the first word of
// NinjaTrader's name, "ES 12-26" is ES). The final pulls go one contract at a time through the same gate, oldest key first, one a
// pass of the bars worker. Each captured trade also carries the bid and ask its side was judged by (LiveSideTagger: the quote as
// of the trade, the same one the side rule used; none when that quote was missing or stale): the raw line "u,p,v,s,m,b,a" (b and
// a empty when not known). A raw line of an earlier release ("u,p,v,s,m") still reads, with no bid or ask. With
// "tickFileQuotes = on" (OFF by default, review D1: an older Desk or caretaker refuses six columns) the chunk's cols are
// "u","p","v","s","b","a" (null when not known) and the final pull's day parts carry history's own bid and ask the same way (for
// the master days); off, both are 0.7.x's four columns "u","p","v","s" byte for byte. The history check is unchanged either way:
// it compares the trades only, b and a are carried, never checked. "tickFileMorning = off" turns off the weekday morning catch-up of the final pull (default on, as before): the evening
// window and the weekend stay.
//
// 1. Live capture. Every NQ trade ChartBridge already receives (OnMarketData, after the pages, the tape and the other work, in its
//    own try; 0.8.0: every trade of a root in tickFileRoots) is put on a bounded queue: one counter read and one enqueue, never a lock the order lane or the chart feed holds, never
//    a file or a clock read there. A full queue DROPS the trade and counts it (droppedQueue); it never waits. A thread of its own
//    (BelowNormal) writes the queue to ticks/<session>_<contract>.raw, one line a trade ("u,p,v,s,m,b,a": UTC ms, price, volume, side,
//    side method, bid, ask; 0.8.0 added b and a), every 250 ms, whole lines only. Over tickFileMaxMB a batch is dropped and counted (droppedDisk).
// 2. Chunks. Another thread (BelowNormal) cuts each raw file every 3 minutes into chunks of at most 20,000 trades (byte ranges noted
//    in <same>.state, so a resend is the same chunk) and posts them to The Desk's POST /api/ticks/chunk (10 s each). The Desk keys a
//    chunk by contract, session, PC, run and seq and ignores one sent again. Chunks go at any hour: they go to The Desk, never to
//    NinjaTrader. NO request goes to NinjaTrader for them.
// 3. The final file. After the close, on the bars worker, in the evening window (ChartBridgeBars.In1sStartWindow, named for the 1
//    second bars that used it until 0.6.15: 16:15 to 17:50 New York on weekdays, the
//    weekend while shut; never in trading hours) and, as a catch-up for a session closed and not done (Anthony 2026-11-03: he may
//    close NinjaTrader before 16:15), on weekday mornings before 09:15 New York (this pull only), through the 0.3.5 gate, one tick
//    request per captured session, from the open to the close (NinjaTrader's history), checked against the live capture second by
//    second (TickCheck). The history is the master when the check passes: exact, filled (history has trades the live capture
//    missed, never fewer) or, from 0.6.14 (Anthony 2026-11-03), short (history has fewer in some seconds, but at least 90 percent of
//    the live trades over the span the live capture covered); it fails only when history has no trades or is under that 90 percent.
//    Holes (60 seconds or more between two history trades, or from the session's open to history's first trade, or from its last
//    trade to the close, with a live trade inside more than 1 s from both ends, or over a known capture gap: inGap, not at the
//    close) never fail the day: they are listed in the check for the backtests to skip. A day failed under the old rule with its raw still there is checked again once (tickrule.txt). The day
//    goes to POST /api/ticks/day in parts. The raw is deleted only when the check passed and The Desk answers "stored" and "packed" true; a failed
//    day keeps its raw until Anthony rules.
//    Stored but not packed (2026-11-03): only the day's last part is kept (.day.last) and sent again at most once a day in the
//    final pull's windows; when The Desk answers stored and packed the raw, its state and the part are deleted (AskPacked).
//    Raw files older than 7 days are listed in /diag (tickFile.rawOld).
// 4. The raw guard (0.9.3, Infrastructure Directive 005 T1.7: "Design protection against raw deletion before verified archival,
//    including refusal and early-pruning paths. A nightly copy alone cannot guarantee preservation."). Before ChartBridge deletes a
//    file that holds trades with no other copy it made itself, or the sender's ledger (a .raw, a .state, a .day.jsonl waiting, a day set aside as
//    .day.jsonl.refused or .day.jsonl.unstored), on every path that deletes one (the raw deleted once packed, the leftovers of a
//    packed day, the prune of another root's old or refused day), it asks for an archive receipt: a file in the folder config.txt's
//    rawArchive names, called as the file is or as the file is plus "." and the first 8 hex digits of its sha256 (the layout of the
//    server's 17:55 copy, archive-raw.ps1), of the same size and the same sha256, both read by ChartBridge itself at that moment.
//    Without one nothing of that session and contract is deleted: the files are kept ("held"), the Output window and one line in
//    ticks/tickledger.txt say why in words (once each reason a run), /diag tickFile.rawGuard counts them, and the delete is tried
//    again at each look at the folder (a copy that appears later releases it then). A file, or its archive copy, that changed after
//    it was checked is not deleted. An archive that is the ticks folder under another name, inside it, or holding it, is refused.
//    Held files never count against tickFileMaxMB (the guard never costs the capture a trade); over rawHeldMaxMB (default 2048) of
//    held files, or under rawMinFreeMB (default 20480) free on the drive, /diag and the Output window raise an alert, and still
//    nothing is deleted. rawArchive not set: nothing is deleted at all (every such delete is held, and one Output line at the start
//    says so). rawGuard = off: 0.9.2's deletes and Output words, no ledger; /diag says it is off. A file that holds no trades of its own (.day.last, a copy of a part The Desk stored; .day.sent;
//    .day.asked) and a day file replaced by a newer set of the same day are deleted as before.
//
// Only market data and the PC name leave this PC. This file never places, changes or cancels an order and never touches the order
// lane. Written in C# 5 syntax on purpose so it compiles on every NinjaTrader 8 release.

#region Using declarations
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    // One trade: U its time in UTC ms, P price, V volume, S side (1 buy, -1 sell, 0 none), M the side's method (ChartBridgeSides).
    // 0.8.0: B and A, the bid and ask: live, the quote the side was judged by; history, NinjaTrader's stored quote at the trade
    // (never read by the check); not known when NaN or not above 0
    // (ChartBridgeTicks.QuoteKnown), so a TickRec made without them has none.
    public struct TickRec
    {
        public long U;
        public double P;
        public long V;
        public int S, M;
        public double B, A;
        public bool Other;   // 0.8.0 (review D7): a root other than NQ: its own queue count, budget and drops
        public string Contract;
        public double Tick;
    }

    // The check of a session's live capture against NinjaTrader's history, second by second.
    public class TickCheckResult
    {
        public string Status = "failed";   // "exact", "filled", "short" or "failed" (TickCheck.IsPassed: the first three pass)
        public long LiveTicks, LiveVolume, HistTicks, HistVolume, SecondsLiveMissed, TicksLiveMissed, SecondsHistShort, TicksHistShort;
        public readonly List<long[]> Detail = new List<long[]>();   // {second (UTC ms), live trades, history trades}
        // 0.6.14 (Anthony 2026-11-03): the span the share is judged over (TickCheck.Compare): its seconds and the trades of each in
        // it; SpanWhole when that is the whole first to last live span (no known gap, or the span left by the gaps too small);
        // history's share of live's there (NaN when no live trade is in it); and every hole: {from UTC ms (the history trade before
        // it, or the session's open), to UTC ms (the history trade after it, exclusive), live trades in it, 1 when it overlaps a known
        // capture gap else 0}. Holes are not second-aligned.
        public long CoveredLive, CoveredHist, CoveredSeconds;
        public bool SpanWhole;
        public double HistoryShare = double.NaN;
        public readonly List<long[]> Holes = new List<long[]>();
        public bool Passed { get { return TickCheck.IsPassed(Status); } }
    }

    public static class TickCheck
    {
        public static int DetailMax = 20;   // seconds listed of each kind
        // Anthony's decision of 2026-11-03: "the only failure should be very large gaps in the day, or days that are unusable for a
        // backtesting purpose, small inconsistency does not matter to me"; "even a 1 minute gap should not fail the whole day, that
        // gap just should not be used for testing".
        public const int ThinSharePercent = 90;    // history under 90 percent of live's trades in the span: failed
        // A hole is bounded by history trades (the coordinator for Anthony, the PR #79 third re-review): a time with no history trade
        // of at least HoleMinMs, in ms (no second alignment, so a real minute is never missed by where it falls in its seconds).
        public const int HoleMinMs = 60000;
        // The skew measured on WORK (2026-11-02, five seconds of one day): history's time of a trade runs 4 ms early to 106 ms late
        // against the live feed (history = live + d, d from -4 to +106 ms). Kept as the record of what was measured.
        public const int SkewEarlyMs = 4, SkewLateMs = 106;
        // The margin a live trade must keep from both history trades that bound a silence to prove history lost trades there: wider
        // than the measured skew on purpose (the coordinator for Anthony, the PR #79 third re-review: a few stamps later than 106 ms
        // would otherwise make false holes in a quiet market; a second costs nothing at minute scale).
        public const int HoleMarginMs = 1000;
        // The coordinator for Anthony, 2026-11-03 (the PR #79 review): judge on the whole first to last live span when the span left
        // by the known gaps has fewer than 600 seconds or fewer than 1,000 live trades (a short run, or most chunks flagged: a sliver
        // of a span would let the skew fail a good day).
        public const int MinCoveredSeconds = 600;
        public const int MinCoveredLive = 1000;
        public const int Rule = 2;                 // the check's rule: 2 from 0.6.14 (1, every second history short failed, before)

        // The statuses that pass: history is the day's record.
        public static bool IsPassed(string status) { return status == "exact" || status == "filled" || status == "short"; }

        public static TickCheckResult Compare(IList<TickRec> live, IList<TickRec> hist) { return Compare(live, hist, null, long.MinValue, long.MinValue); }
        public static TickCheckResult Compare(IList<TickRec> live, IList<TickRec> hist, IList<long[]> gaps) { return Compare(live, hist, gaps, long.MinValue, long.MinValue); }
        public static TickCheckResult Compare(IList<TickRec> live, IList<TickRec> hist, IList<long[]> gaps, long openMs) { return Compare(live, hist, gaps, openMs, long.MinValue); }

        // Per UTC second: the trades and volume of each.
        //   failed: history has no trades, or history is thin: in the span its trades are under ThinSharePercent of live's.
        //   short: passed, history has fewer trades or less volume than live in some second (information only: NinjaTrader's history
        //     stamps a trade up to about 0.1 s later than the live feed, so a trade late in its second lands in the next one).
        //   filled: passed, history has more in some seconds (the live capture missed them: a disconnect, a late start), never less.
        //   exact: passed, every second the same.
        // The span: every second from the first live trade's second to the last live trade's second, both included, less the
        // seconds strictly inside a known capture gap (gaps: {a, b} UTC ms, the last live trade before the gap and the first after
        // it; long.MinValue / long.MaxValue for an open end). When what the gaps leave has fewer than MinCoveredSeconds seconds or
        // fewer than MinCoveredLive live trades, the span is the whole first to last live span (SpanWhole).
        // A hole (never failing the day): the time between two consecutive history trades, or from the session's open (openMs, when
        // known) to history's first trade, from a to b (UTC ms), when b - a >= HoleMinMs and either
        //   - a live trade lies strictly between a + HoleMarginMs and b - HoleMarginMs (no skew explains it: history lost trades
        //     there), or
        //   - the time overlaps a known capture gap (inGap: the live capture could not see it, so nobody vouches for it).
        // And the time from history's last trade to the session's close (closeMs, when known), on live evidence only (never inGap: an
        // early close or a capture that ends with the day lists nothing). Listed {a, b (exclusive), the live trades strictly inside,
        // inGap}. A time with no live trade beyond the margin and no gap is a quiet market, not a hole.
        public static TickCheckResult Compare(IList<TickRec> live, IList<TickRec> hist, IList<long[]> gaps, long openMs, long closeMs)
        {
            TickCheckResult r = new TickCheckResult();
            SortedDictionary<long, long[]> by = new SortedDictionary<long, long[]>();   // second -> {live n, live v, hist n, hist v}
            long liveFrom = long.MaxValue, liveTo = long.MinValue;
            foreach (TickRec x in live)
            {
                long[] a = Slot(by, x.U); a[0]++; a[1] += x.V; r.LiveTicks++; r.LiveVolume += x.V;
                long s = Sec(x.U); if (s < liveFrom) liveFrom = s; if (s > liveTo) liveTo = s;
            }
            foreach (TickRec x in hist) { long[] a = Slot(by, x.U); a[2]++; a[3] += x.V; r.HistTicks++; r.HistVolume += x.V; }
            int missedListed = 0, shortListed = 0;
            foreach (KeyValuePair<long, long[]> kv in by)
            {
                long[] a = kv.Value;
                if (a[0] > a[2] || a[1] > a[3])
                {
                    r.SecondsHistShort++; r.TicksHistShort += Math.Max(0, a[0] - a[2]);
                    if (shortListed++ < DetailMax) r.Detail.Add(new long[] { kv.Key, a[0], a[2] });
                }
                else if (a[2] > a[0] || a[3] > a[1])
                {
                    r.SecondsLiveMissed++; r.TicksLiveMissed += a[2] - a[0];
                    if (missedListed++ < DetailMax) r.Detail.Add(new long[] { kv.Key, a[0], a[2] });
                }
            }
            FindHoles(r, live, hist, gaps, openMs, closeMs);
            if (r.LiveTicks > 0)
            {
                long all = (liveTo - liveFrom) / 1000 + 1;
                Cover(r, by, liveFrom, liveTo, gaps);
                if (r.CoveredSeconds == all) r.SpanWhole = true;
                else if (r.CoveredSeconds < MinCoveredSeconds || r.CoveredLive < MinCoveredLive) { Cover(r, by, liveFrom, liveTo, null); r.SpanWhole = true; }
                r.HistoryShare = (double)r.CoveredHist / r.CoveredLive;
            }
            bool thin = r.CoveredLive > 0 && r.CoveredHist * 100 < r.CoveredLive * ThinSharePercent;
            if (r.HistTicks == 0 || thin) r.Status = "failed";
            else if (r.SecondsHistShort > 0) r.Status = "short";
            else if (r.SecondsLiveMissed > 0) r.Status = "filled";
            else r.Status = "exact";
            r.Detail.Sort((x, y) => x[0].CompareTo(y[0]));
            return r;
        }

        // The holes (see Compare), oldest first: from the open to history's first trade, between consecutive history trades, and from
        // history's last trade to the close (live evidence only).
        private static void FindHoles(TickCheckResult r, IList<TickRec> live, IList<TickRec> hist, IList<long[]> gaps, long openMs, long closeMs)
        {
            if (hist.Count == 0) return;
            long[] hu = new long[hist.Count], lu = new long[live.Count];
            for (int i = 0; i < hu.Length; i++) hu[i] = hist[i].U;
            for (int i = 0; i < lu.Length; i++) lu[i] = live[i].U;
            Array.Sort(hu); Array.Sort(lu);
            for (int i = openMs == long.MinValue ? 1 : 0; i < hu.Length; i++)
            {
                long a = i == 0 ? openMs : hu[i - 1], b = hu[i];
                if (b - a < HoleMinMs) continue;
                bool inGap = OverGap(a, b, gaps);
                if (inGap || Between(lu, a + HoleMarginMs, b - HoleMarginMs) > 0) r.Holes.Add(new long[] { a, b, Between(lu, a, b), inGap ? 1 : 0 });
            }
            long last = hu[hu.Length - 1];
            if (closeMs != long.MinValue && closeMs - last >= HoleMinMs && Between(lu, last + HoleMarginMs, closeMs - HoleMarginMs) > 0)
                r.Holes.Add(new long[] { last, closeMs, Between(lu, last, closeMs), 0 });
        }

        // The values of the sorted array strictly between lo and hi.
        private static long Between(long[] sorted, long lo, long hi)
        {
            if (hi <= lo) return 0;
            return First(sorted, hi, false) - First(sorted, lo, true);
        }
        // The index of the first value above x (after) or at least x (not after).
        private static int First(long[] sorted, long x, bool after)
        {
            int lo = 0, hi = sorted.Length;
            while (lo < hi) { int m = (lo + hi) >> 1; if (after ? sorted[m] <= x : sorted[m] < x) lo = m + 1; else hi = m; }
            return lo;
        }

        // Whether the time (a, b) overlaps a known gap (gaps: {a, b} UTC ms, open intervals; long.MinValue / MaxValue an open end).
        private static bool OverGap(long a, long b, IList<long[]> gaps)
        {
            if (gaps == null || b <= a) return false;
            foreach (long[] g in gaps) if (Math.Max(a, g[0]) < Math.Min(b, g[1])) return true;
            return false;
        }

        private static void Cover(TickCheckResult r, SortedDictionary<long, long[]> by, long from, long to, IList<long[]> gaps)
        {
            r.CoveredLive = 0; r.CoveredHist = 0; r.CoveredSeconds = 0;
            for (long t = from; t <= to; t += 1000) if (!InGap(t, gaps)) r.CoveredSeconds++;
            foreach (KeyValuePair<long, long[]> kv in by)
            {
                long t = kv.Key;
                if (t < from || t > to || InGap(t, gaps)) continue;
                r.CoveredLive += kv.Value[0]; r.CoveredHist += kv.Value[2];
            }
        }

        // A second strictly inside a known gap: after the second of its last live trade before and before the second of the first after.
        public static bool InGap(long t, IList<long[]> gaps)
        {
            if (gaps == null) return false;
            foreach (long[] g in gaps)
                if ((g[0] == long.MinValue || t > Sec(g[0])) && (g[1] == long.MaxValue || t < Sec(g[1]))) return true;
            return false;
        }

        public static long Sec(long u) { return u - ((u % 1000) + 1000) % 1000; }

        private static long[] Slot(SortedDictionary<long, long[]> by, long u)
        {
            long t = Sec(u);
            long[] a;
            if (!by.TryGetValue(t, out a)) { a = new long[4]; by[t] = a; }
            return a;
        }
    }

    // NinjaTrader's trades of one session, read once on its thread (no other copy kept), sides by ChartBridge's rule.
    public class TickDayBuild
    {
        public readonly List<TickRec> Ticks = new List<TickRec>();
        public long BidAsk, TickRule, None, Outside;
        public string QuoteError;
    }

    public static class ChartBridgeTicks
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        // The default root (0.8.0: the default of tickFileRoots; before 0.8.0 the only one).
        public const string Root = "NQ";

        // ---------------------------------------------------------- settings (config.txt)
        private static bool off, morningOff, quotesOn;
        public static long MaxBytes = 2048L * 1024 * 1024;
        // 0.8.0 (review D7, ES must never cost NQ data): the roots other than NQ have their own budget inside tickFileMaxMB
        // (tickFileOtherMB, default 512, at most half of tickFileMaxMB). While another root is listed or has files here, NQ's files
        // may use tickFileMaxMB less that budget and the others that budget, each dropping only its own trades when over it; with
        // NQ only and no other root's files, NQ has the whole of tickFileMaxMB, as before.
        public static long OtherMaxBytes = 512L * 1024 * 1024;
        public static long OtherBudget { get { return Math.Min(OtherMaxBytes, MaxBytes / 2); } }
        // 0.8.0: the roots captured (tickFileRoots), upper case, each once; read on the hot path as one array (replaced whole, never changed).
        private static volatile string[] roots = new string[] { Root };
        public static string[] Roots { get { return (string[])roots.Clone(); } }
        public static bool On { get { return ChartBridgeBars.Enabled && !off; } }
        // 0.8.0: the weekday morning catch-up of the final pull (tickFileMorning; on by default, as before).
        public static bool Morning { get { return !morningOff; } }
        // 0.8.0 (review D1): the bid and ask in what goes to The Desk (tickFileQuotes; OFF by default). Off, chunks and day parts are
        // 0.7.x's four columns u,p,v,s byte for byte, so a Desk (and a caretaker) that takes only those never refuses them; the raw
        // line keeps b and a on this PC either way. On, the six columns u,p,v,s,b,a. The install card turns it on once The Desk and
        // the caretaker 1.7.0 that read the six are installed. It applies to what is sent from then on (a chunk or a day file written
        // before keeps its form; a chunk is made again from the raw at each send, so it follows the switch).
        public static bool Quotes { get { return quotesOn; } }
        public static void ResetConfig() { off = false; morningOff = false; quotesOn = false; MaxBytes = 2048L * 1024 * 1024; OtherMaxBytes = 512L * 1024 * 1024; roots = new string[] { Root }; ResetGuardConfig(); }
        public static bool ReadConfig(string key, string val)
        {
            if (ReadGuardConfig(key, val)) return true;   // 0.9.3: rawGuard, rawArchive, rawHeldMaxMB, rawMinFreeMB
            string v = (val ?? "").Trim().ToLowerInvariant();
            if (key == "tickFile") { off = v == "off" || v == "false" || v == "0"; return true; }
            if (key == "tickFileRoots") { roots = ParseRoots(val); return true; }
            if (key == "tickFileOtherMB")
            {
                long mb;
                if (long.TryParse(v, NumberStyles.Integer, Inv, out mb) && mb >= 16) OtherMaxBytes = mb * 1024 * 1024;
                return true;
            }
            if (key == "tickFileQuotes")
            {
                if (v == "on" || v == "true" || v == "1") quotesOn = true;
                else if (v == "off" || v == "false" || v == "0") quotesOn = false;
                return true;   // any other value leaves it as it is (off unless an earlier line turned it on)
            }
            if (key == "tickFileMorning")
            {
                if (v == "off" || v == "false" || v == "0") morningOff = true;
                else if (v == "on" || v == "true" || v == "1") morningOff = false;
                return true;   // any other value leaves it as it is (on unless an earlier line turned it off)
            }
            if (key == "tickFileMaxMB")
            {
                long mb;
                if (long.TryParse(v, NumberStyles.Integer, Inv, out mb) && mb >= 16) MaxBytes = mb * 1024 * 1024;
                return true;
            }
            return false;
        }

        // tickFileRoots: a comma list of roots, upper case, each once, in the order given; a word that is not letters and digits only
        // is left out; a list left empty (no line, "tickFileRoots =", or nothing usable) is NQ only, the default (tickFile = off is
        // the way to capture nothing).
        public static string[] ParseRoots(string val)
        {
            List<string> list = new List<string>();
            foreach (string part in (val ?? "").Split(','))
            {
                string r = part.Trim().ToUpperInvariant();
                if (r.Length == 0 || r.Length > 8 || !r.All(ch => (ch >= 'A' && ch <= 'Z') || (ch >= '0' && ch <= '9'))) continue;
                if (!list.Contains(r)) list.Add(r);
            }
            return list.Count > 0 ? list.ToArray() : new string[] { Root };
        }

        // The root of a contract, from NinjaTrader's name ("ES 12-26" is ES): its first word, upper case ("" when none).
        public static string RootOfContract(string contract)
        {
            string c = (contract ?? "").Trim();
            int sp = c.IndexOf(' ');
            return (sp < 0 ? c : c.Substring(0, sp)).ToUpperInvariant();
        }

        // A bid or ask is known when it is a number above 0 (NaN, or 0 from a TickRec made without one, is not).
        public static bool QuoteKnown(double x) { return !double.IsNaN(x) && x > 0; }

        // ---------------------------------------------------------- timing (fields so the harness can shorten them)
        public static int QueueMax = 200000;
        // 0.8.0 (review D7): the roots other than NQ queue on their own count, up to OtherQueueMax; NQ's QueueMax is its own, so a
        // burst of ES never fills the queue NQ's trades need.
        public static int OtherQueueMax = 100000;
        // 0.8.0 (review D7): a root other than NQ keeps no file older than this many days, nor a day The Desk refused (PruneOthers).
        // 14: twice rawOld's 7 days. By then every final pull try (3, 15 minutes apart, in the next windows) and a week of daily
        // packed asks are long past and /diag has listed the raw in rawOld for a week; a day still not packed then will not be
        // without a hand fix, so it only takes room NQ may need. NQ is never pruned: its raw is the record behind its master day.
        public static int OtherKeepDays = 14;
        public static int WriteEveryMs = 250;
        public static int SendEveryMs = 10000;        // the sender looks every 10 s
        public static int ChunkEveryMs = 180000;      // and cuts chunks every 3 minutes
        public static int ChunkMaxTicks = 20000;
        public static int PartMaxTicks = 20000;
        public static int TimeoutMs = 10000;
        public static int FailRetryMs = 60000;
        public static int NoDeskRetryMs = 1800000;
        public static int RawOldDays = 7;
        public static int MaxTries = 3;
        public static int RetryMinutes = 15;

        public static string Folder { get { return Path.Combine(ChartBridgeConfig.Folder, "ticks"); } }
        private static string DaysFile { get { return Path.Combine(Folder, "tickdays.txt"); } }

        // ---------------------------------------------------------- 1. the live capture (hot path)
        private static readonly ConcurrentQueue<TickRec> Queue = new ConcurrentQueue<TickRec>();
        private static int queued, queuedOther;   // NQ's trades waiting, the other roots' (review D7)
        private static volatile bool capturing;
        private static long droppedQueue, droppedDisk, outside, written, feedDrops, lostTotal;
        private static long droppedQueueOther, droppedDiskOther, lostTotalOther, pruned;   // review D7: the other roots' part of the drops

        // From OnMarketData for every live trade: the roots of tickFileRoots only (NQ by default), never blocks (a full queue drops
        // and counts). bid, ask (0.8.0): the quote the side was judged by (NaN when none).
        public static void OnTrade(string root, string contract, double tick, double utcMs, double price, long volume, int side, int method)
        {
            OnTrade(root, contract, tick, utcMs, price, volume, side, method, double.NaN, double.NaN);
        }
        public static void OnTrade(string root, string contract, double tick, double utcMs, double price, long volume, int side, int method, double bid, double ask)
        {
            if (!capturing || root == null || Array.IndexOf(roots, root) < 0) return;
            bool other = root != Root;
            if (other)
            {
                // review D7: another root has its own count and limit; NQ's below is never reached by it
                if (Interlocked.Increment(ref queuedOther) > OtherQueueMax)
                {
                    Interlocked.Decrement(ref queuedOther);
                    Interlocked.Increment(ref droppedQueue); Interlocked.Increment(ref droppedQueueOther);
                    NoteLostOther((long)Math.Floor(utcMs), (long)Math.Floor(utcMs), 1);
                    return;
                }
                Queue.Enqueue(new TickRec { U = (long)Math.Floor(utcMs), P = price, V = volume, S = side, M = method, B = bid, A = ask, Contract = contract, Tick = tick, Other = true });
                return;
            }
            if (Interlocked.Increment(ref queued) > QueueMax)
            {
                Interlocked.Decrement(ref queued);
                Interlocked.Increment(ref droppedQueue);
                NoteLost((long)Math.Floor(utcMs), (long)Math.Floor(utcMs), 1);   // the drop path only: three more counters, no lock
                return;
            }
            Queue.Enqueue(new TickRec { U = (long)Math.Floor(utcMs), P = price, V = volume, S = side, M = method, B = bid, A = ask, Contract = contract, Tick = tick });
        }

        // A feed drop while the market is open (ChartBridgeServer.FeedDropped): the next chunk of every file of the session it falls
        // in says the capture may have a hole (not the hot path: a feed drop is rare, so its time is read here).
        public static void NoteFeedDrop()
        {
            if (!capturing) return;
            DropTimes.Enqueue((long)Math.Round(ChartBridgeTime.UtcMs(ChartBridgeBars.UtcNow())));
            Interlocked.Increment(ref feedDrops);
        }

        // Trades lost (a full queue, a full disk) between the UTC ms first and last: counted, and the times kept so the drops go to the
        // session(s) they fall in (TakeDrops).
        private static void NoteLost(long first, long last, long n)
        {
            Interlocked.CompareExchange(ref firstLostU, first, 0);
            Interlocked.Exchange(ref lastLostU, last);
            Interlocked.Add(ref lostTotal, n);
        }
        private static long firstLostU, lastLostU;
        // review D7: the other roots' lost trades go to their own sessions' drops, never to NQ's files (an ES drop is no NQ gap)
        private static void NoteLostOther(long first, long last, long n)
        {
            Interlocked.CompareExchange(ref firstLostUOther, first, 0);
            Interlocked.Exchange(ref lastLostUOther, last);
            Interlocked.Add(ref lostTotalOther, n);
        }
        private static long firstLostUOther, lastLostUOther;
        private static readonly ConcurrentQueue<long> DropTimes = new ConcurrentQueue<long>();

        // ---------------------------------------------------------- the files of one session and contract
        // Carried: a later chunk of a cut that took drops: its gaps (1) is the flag only, not a count (the cut's first chunk has them).
        private class Cut { public int Seq; public long From, To; public int N; public long Lost, Gaps, BidAsk, TickRule, None; public bool Carried; }
        private class KeyFiles
        {
            public string Key, Session, Contract, Raw, State, Run;
            public double Tick = 0.25;
            public long CutTo;
            public long LostSeen, GapsSeen;   // the session's drops (SessionDrops) already put on a chunk of this file, this run
            public bool MadeHere, CutThisRun; // the files made by this run; a cut made by this run
            public readonly List<Cut> Cuts = new List<Cut>();
            public readonly HashSet<int> Sent = new HashSet<int>(), Aside = new HashSet<int>();
        }
        private static readonly object Sync = new object();
        private static readonly Dictionary<string, KeyFiles> Keys = new Dictionary<string, KeyFiles>();
        private static readonly Dictionary<string, string> LastSent = new Dictionary<string, string>();
        private static long diskBytes, otherBytes;   // the folder's bytes, and of them the other roots' files (review D7)

        public static string KeyOf(string session, string contract) { return session + " " + contract; }
        // The contract of a key ("2026-12-08 ES 12-26" is "ES 12-26"): what follows the session date and its space.
        public static string ContractOfKey(string key) { return key != null && key.Length > 11 ? key.Substring(11) : ""; }
        public static string BaseOf(string key)
        {
            StringBuilder b = new StringBuilder();
            foreach (char ch in key) b.Append(char.IsLetterOrDigit(ch) || ch == '-' ? ch : '_');
            return b.ToString();
        }
        private static string NewId() { return Guid.NewGuid().ToString("N").Substring(0, 12); }

        // On the writer's or sender's thread: the key's files, made on the first trade (state: "run <id>", "tick <size>").
        private static KeyFiles FilesOf(string session, string contract, double tick, bool make)
        {
            string key = KeyOf(session, contract);
            lock (Sync)
            {
                KeyFiles k;
                if (Keys.TryGetValue(key, out k)) return k;
                string b = Path.Combine(Folder, BaseOf(key));
                k = new KeyFiles { Key = key, Session = session, Contract = contract, Raw = b + ".raw", State = b + ".state" };
                if (File.Exists(k.State)) ReadState(k);
                else if (make)
                {
                    Directory.CreateDirectory(Folder);
                    k.Run = NewId(); k.Tick = tick > 0 ? tick : 0.25; k.MadeHere = true;
                    File.WriteAllLines(k.State, new string[] { "run " + k.Run, "tick " + k.Tick.ToString("R", Inv), "contract " + contract, "session " + session });
                }
                else return null;
                Keys[key] = k;
                return k;
            }
        }

        private static void ReadState(KeyFiles k)
        {
            foreach (string raw in File.ReadAllLines(k.State))
            {
                string[] f = raw.Trim().Split(' ');
                if (f.Length < 2) continue;
                if (f[0] == "run") k.Run = f[1];
                else if (f[0] == "tick") { double t; if (double.TryParse(f[1], NumberStyles.Float, Inv, out t) && t > 0) k.Tick = t; }
                else if (f[0] == "cut" && f.Length >= 11)
                {
                    Cut c = new Cut();
                    c.Seq = int.Parse(f[1], Inv); c.From = long.Parse(f[2], Inv); c.To = long.Parse(f[3], Inv); c.N = int.Parse(f[4], Inv);
                    c.Lost = long.Parse(f[5], Inv); c.Gaps = long.Parse(f[6], Inv); c.BidAsk = long.Parse(f[7], Inv); c.TickRule = long.Parse(f[8], Inv); c.None = long.Parse(f[9], Inv);
                    c.Carried = f[10] == "c";
                    k.Cuts.Add(c); if (c.To > k.CutTo) k.CutTo = c.To;
                }
                else if (f[0] == "sent") k.Sent.Add(int.Parse(f[1], Inv));
                else if (f[0] == "aside") k.Aside.Add(int.Parse(f[1], Inv));
            }
            if (k.Run == null) k.Run = NewId();
        }

        // ---------------------------------------------------------- the writer
        // One pass: the queue to the raw files, whole lines. Public for the harness. One writer at a time (an old writer thread
        // still finishing after a restart and the new one never append to a raw file together).
        private static readonly object WriteSync = new object();
        private static readonly Dictionary<string, long> WrittenByRoot = new Dictionary<string, long>();   // 0.8.0: /diag byRoot (this run)
        public static int WriteOnce() { lock (WriteSync) return WriteBatch(); }
        private static int WriteBatch()
        {
            List<TickRec> batch = new List<TickRec>();
            TickRec x;
            while (batch.Count < 400000 && Queue.TryDequeue(out x)) { batch.Add(x); if (x.Other) Interlocked.Decrement(ref queuedOther); else Interlocked.Decrement(ref queued); }
            if (batch.Count == 0) return 0;
            // review D7: each lane against its own budget; a lane over it drops only its own trades
            long total = Interlocked.Read(ref diskBytes), oth = Interlocked.Read(ref otherBytes), budget = OtherBudget;
            bool nqFull = total - oth > MaxBytes - (OtherLane() ? budget : 0);
            bool otherFull = oth > budget || total > MaxBytes;
            if (nqFull || otherFull)
            {
                List<TickRec> keep = new List<TickRec>(), lostNq = new List<TickRec>(), lostOther = new List<TickRec>();
                foreach (TickRec r in batch) (r.Other ? (otherFull ? lostOther : keep) : (nqFull ? lostNq : keep)).Add(r);
                if (lostNq.Count > 0)
                {
                    Interlocked.Add(ref droppedDisk, lostNq.Count); NoteLost(lostNq[0].U, lostNq[lostNq.Count - 1].U, lostNq.Count);
                    error = "the ticks folder is over tickFileMaxMB (" + (MaxBytes / 1048576) + " MB" + (OtherLane() ? ", less the other roots' " + (budget / 1048576) + " MB" : "") + "): NQ trades are not written";
                }
                if (lostOther.Count > 0)
                {
                    Interlocked.Add(ref droppedDisk, lostOther.Count); Interlocked.Add(ref droppedDiskOther, lostOther.Count);
                    NoteLostOther(lostOther[0].U, lostOther[lostOther.Count - 1].U, lostOther.Count);
                    if (lostNq.Count == 0) error = "the other roots' tick files are over their " + (budget / 1048576) + " MB (tickFileOtherMB, inside tickFileMaxMB): their trades are not written; NQ's are";
                }
                batch = keep;
                if (batch.Count == 0) return 0;
            }
            Dictionary<string, StringBuilder> lines = new Dictionary<string, StringBuilder>();
            Dictionary<string, TickRec> firstOf = new Dictionary<string, TickRec>(), lastOf = new Dictionary<string, TickRec>();
            long hourKey = long.MinValue; DateTime hourDate = DateTime.MinValue; string hourSession = null;
            foreach (TickRec r in batch)
            {
                long hk = r.U / 3600000L;   // the session of a trade by its New York hour (a session starts and ends on an hour)
                if (hk != hourKey)
                {
                    hourKey = hk;
                    DateTime et = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(hk * 3600000L), ChartBridgeTime.Eastern);
                    hourDate = ChartBridgeBars.SessionDateOfEt(et);
                    hourSession = hourDate == DateTime.MinValue ? null : hourDate.ToString("yyyy-MM-dd", Inv);
                }
                if (hourSession == null) { Interlocked.Increment(ref outside); continue; }
                string key = KeyOf(hourSession, r.Contract ?? "");
                StringBuilder b;
                if (!lines.TryGetValue(key, out b)) { b = new StringBuilder(); lines[key] = b; firstOf[key] = r; }
                lastOf[key] = r;
                b.Append(r.U.ToString(Inv)).Append(',').Append(r.P.ToString("R", Inv)).Append(',').Append(r.V.ToString(Inv)).Append(',')
                 .Append(r.S.ToString(Inv)).Append(',').Append(r.M.ToString(Inv)).Append(',');
                if (QuoteKnown(r.B)) b.Append(r.B.ToString("R", Inv));   // 0.8.0: the bid and ask, empty when not known
                b.Append(',');
                if (QuoteKnown(r.A)) b.Append(r.A.ToString("R", Inv));
                b.Append('\n');
            }
            int n = 0;
            foreach (KeyValuePair<string, StringBuilder> kv in lines)
            {
                TickRec f = firstOf[kv.Key];
                byte[] bytes = Encoding.ASCII.GetBytes(kv.Value.ToString());
                int c = 0; foreach (char ch in kv.Value.ToString()) if (ch == '\n') c++;
                try
                {
                    KeyFiles k = FilesOf(kv.Key.Substring(0, 10), f.Contract ?? "", f.Tick, true);
                    using (FileStream fs = new FileStream(k.Raw, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete))
                        fs.Write(bytes, 0, bytes.Length);
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException) && !(ex is UnauthorizedAccessException)) throw;
                    // 0.9.3 (the review, S4): a batch the disk refused (full, or the file not writable) is counted as dropped,
                    // never lost unseen: held files no longer count against tickFileMaxMB, so a full disk can reach this
                    TickRec l = lastOf[kv.Key];
                    Interlocked.Add(ref droppedDisk, c);
                    if (f.Other) { Interlocked.Add(ref droppedDiskOther, c); NoteLostOther(f.U, l.U, c); } else NoteLost(f.U, l.U, c);
                    error = "the tick file could not be written (" + (ex is UnauthorizedAccessException ? "no access" : "the disk refused it: full, or in use") + "): " + c + " trades not written";
                    continue;
                }
                Interlocked.Add(ref diskBytes, bytes.Length);
                if (RootOfContract(f.Contract) != Root) Interlocked.Add(ref otherBytes, bytes.Length);
                n += c;
                string root = RootOfContract(f.Contract);
                lock (Sync) { long w; WrittenByRoot.TryGetValue(root, out w); WrittenByRoot[root] = w + c; }
            }
            Interlocked.Add(ref written, n);
            return n;
        }

        // review D7: whether the other roots' budget is set aside (another root listed, or another root's files in the folder).
        private static bool OtherLane()
        {
            if (Interlocked.Read(ref otherBytes) > 0) return true;
            foreach (string r in roots) if (r != Root) return true;
            return false;
        }

        // ---------------------------------------------------------- 2. chunks
        // Drops go to the session they fall in: per session the running totals {lost, gaps}; each file takes the part it has not put
        // on a chunk yet (KeyFiles.LostSeen, GapsSeen) at its next cut, and only when that cut is made, so a file with nothing to cut
        // keeps them for the cut after (a feed down for a while has nothing to cut). Every file of the session takes them (the roll
        // week has two contracts; a drop is not known to one). lostTaken: the lost trades already given to sessions.
        private static readonly Dictionary<string, long[]> SessionDrops = new Dictionary<string, long[]>();
        private static long lostTaken;
        private static DateTime runStartUtc = DateTime.MinValue;

        // The session a UTC ms falls in, "yyyy-MM-dd", or null in the break or the weekend.
        public static string SessionOfMs(long u)
        {
            DateTime et = TimeZoneInfo.ConvertTimeFromUtc(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(u), ChartBridgeTime.Eastern);
            DateTime d = ChartBridgeBars.SessionDateOfEt(et);
            return d == DateTime.MinValue ? null : d.ToString("yyyy-MM-dd", Inv);
        }

        // review D7: per session and lane (NQ, or the other roots), so an ES drop never flags NQ's files; a feed drop goes to both.
        private static long[] DropsOf(string session, bool other)
        {
            long[] a;
            string key = other ? session + " other" : session;
            if (!SessionDrops.TryGetValue(key, out a)) { a = new long[2]; SessionDrops[key] = a; }
            return a;
        }
        private static long[] DropsOf(KeyFiles k) { return DropsOf(k.Session, RootOfContract(k.Contract) != Root); }

        // The drops counted since the last cut, put on their sessions' totals (the sender thread, inside CutOnce).
        private static void TakeDrops()
        {
            TakeLost(ref lostTotal, ref lostTaken, ref firstLostU, ref lastLostU, false);
            TakeLost(ref lostTotalOther, ref lostTakenOther, ref firstLostUOther, ref lastLostUOther, true);
            long at;
            while (DropTimes.TryDequeue(out at))
            {
                string s = SessionOfMs(at);
                if (s != null) lock (Sync) { DropsOf(s, false)[1]++; DropsOf(s, true)[1]++; }   // a feed drop: every root's files
            }
        }
        private static long lostTakenOther;
        private static void TakeLost(ref long lostTotalF, ref long lostTakenF, ref long firstF, ref long lastF, bool other)
        {
            long total = Interlocked.Read(ref lostTotalF), lost = total - lostTakenF;
            if (lost <= 0) return;
            long last = Interlocked.Read(ref lastF), first = Interlocked.Exchange(ref firstF, 0);
            if (first == 0) first = last;
            string a = SessionOfMs(first), b = SessionOfMs(last);
            lock (Sync)
            {
                if (a != null) DropsOf(a, other)[0] += lost;
                if (b != null && b != a) DropsOf(b, other)[0] += lost;
            }
            lostTakenF = total;
        }

        // A file this run did not make, or made after its session had opened, may miss trades from before this run's first cut: its
        // first cut this run says gaps 1 or more (a restart is never vouched for; The Desk does not vouch from the chunks before).
        private static bool MayMissBefore(KeyFiles k)
        {
            if (!k.MadeHere) return true;
            DateTime s;
            if (!DateTime.TryParseExact(k.Session, "yyyy-MM-dd", Inv, DateTimeStyles.None, out s)) return true;
            DateTime ou, cu; ChartBridgeBars.SessionUtc(s, out ou, out cu);
            return runStartUtc > ou;
        }

        // Reads the raw file's bytes [from, to) as trades.
        private static List<TickRec> ReadRange(KeyFiles k, long from, long to)
        {
            List<TickRec> list = new List<TickRec>();
            if (to <= from) return list;
            byte[] buf = new byte[to - from];
            using (FileStream fs = new FileStream(k.Raw, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                fs.Seek(from, SeekOrigin.Begin);
                int got = 0;
                while (got < buf.Length) { int r = fs.Read(buf, got, buf.Length - got); if (r <= 0) break; got += r; }
            }
            foreach (string line in Encoding.ASCII.GetString(buf).Split('\n'))
            {
                TickRec t;
                if (ParseLine(line, k.Contract, out t)) list.Add(t);
            }
            return list;
        }

        public static bool ParseLine(string line, string contract, out TickRec t)
        {
            t = new TickRec();
            string[] f = (line ?? "").Trim().Split(',');
            if (f.Length != 5 && f.Length != 7) return false;   // 0.8.0: u,p,v,s,m,b,a; u,p,v,s,m from an earlier release (no bid or ask)
            long u, v; double p; int s, m;
            if (!long.TryParse(f[0], NumberStyles.Integer, Inv, out u) || !double.TryParse(f[1], NumberStyles.Float, Inv, out p) ||
                !long.TryParse(f[2], NumberStyles.Integer, Inv, out v) || !int.TryParse(f[3], NumberStyles.Integer, Inv, out s) ||
                !int.TryParse(f[4], NumberStyles.Integer, Inv, out m)) return false;
            double b = double.NaN, a = double.NaN;
            if (f.Length == 7)
            {
                // an empty (or unreadable) bid or ask is not known; the trade itself still counts
                if (!double.TryParse(f[5], NumberStyles.Float, Inv, out b) || !QuoteKnown(b)) b = double.NaN;
                if (!double.TryParse(f[6], NumberStyles.Float, Inv, out a) || !QuoteKnown(a)) a = double.NaN;
            }
            t = new TickRec { U = u, P = p, V = v, S = s, M = m, B = b, A = a, Contract = contract };
            return true;
        }

        public static List<TickRec> ReadAllLive(string key)
        {
            KeyFiles k;
            lock (Sync) Keys.TryGetValue(key, out k);
            if (k == null || !File.Exists(k.Raw)) return new List<TickRec>();
            return ReadRange(k, 0, new FileInfo(k.Raw).Length);
        }

        // Cuts the bytes after the last cut, to the last whole line, into chunks of at most ChunkMaxTicks. Public for the harness.
        // Never two cutters (the restart race): a cut runs under CutSync and only for the current generation; Start() takes CutSync
        // before it clears the files, so an old sender still cutting finishes first and the new one reads its cuts from the state
        // files; an old sender that comes later finds another generation and cuts nothing. So `cut <seq>` is written once.
        private static readonly object CutSync = new object();
        public static int CutOnce() { return CutOnce(Volatile.Read(ref generation)); }
        private static int CutOnce(int gen)
        {
            lock (CutSync)
            {
                if (gen != Volatile.Read(ref generation)) return 0;
                return CutLocked();
            }
        }
        private static int CutLocked()
        {
            RecountDisk();
            TakeDrops();
            List<KeyFiles> keys; lock (Sync) keys = Keys.Values.ToList();
            int made = 0;
            foreach (KeyFiles k in keys)
            {
                if (!File.Exists(k.Raw)) continue;
                long len = new FileInfo(k.Raw).Length;
                if (len <= k.CutTo) continue;
                long[] tot; lock (Sync) { long[] d = DropsOf(k); tot = new long[] { d[0], d[1] }; }
                long lost = tot[0] - k.LostSeen, gaps = tot[1] - k.GapsSeen;
                if (!k.CutThisRun && MayMissBefore(k)) gaps = Math.Max(gaps, 1);
                // Every chunk of a cut that took drops is flagged (re-review 1): the drop's trades may sit in any of them (a cut of
                // several chunks: the queue full after a writer stall, a minute of more than ChunkMaxTicks). The first chunk carries
                // the counts; the others gaps 1, marked carried ("c") in the state so the day's totals count each drop once.
                bool flagged = lost > 0 || gaps > 0, carried = false;
                byte[] buf = new byte[len - k.CutTo];
                using (FileStream fs = new FileStream(k.Raw, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                {
                    fs.Seek(k.CutTo, SeekOrigin.Begin);
                    int got = 0;
                    while (got < buf.Length) { int r = fs.Read(buf, got, buf.Length - got); if (r <= 0) break; got += r; }
                }
                long baseAt = k.CutTo, pos = baseAt, start = baseAt;   // CutLine moves k.CutTo: the bytes' own start is kept here
                int n = 0; long ba = 0, tr = 0, no = 0;
                List<string> notes = new List<string>();
                int lineAt = 0;
                for (int i = 0; i < buf.Length; i++)
                {
                    if (buf[i] != (byte)'\n') continue;
                    // the line's method (its fifth field: u,p,v,s,m and, from 0.8.0, b,a after it) for the sides' counts
                    int j = lineAt, commas = 0; while (j < i && commas < 4) { if (buf[j] == (byte)',') commas++; j++; }
                    char m = commas == 4 && j < i ? (char)buf[j] : '0';
                    lineAt = i + 1;
                    if (m == '1' || m == '2') ba++; else if (m == '3') tr++; else no++;
                    n++;
                    pos = baseAt + i + 1;
                    if (n >= ChunkMaxTicks) { notes.Add(CutLine(k, start, pos, n, lost, gaps, ba, tr, no, carried)); lost = 0; gaps = flagged ? 1 : 0; carried = flagged; start = pos; n = 0; ba = tr = no = 0; made++; }
                }
                if (n > 0) { notes.Add(CutLine(k, start, pos, n, lost, gaps, ba, tr, no, carried)); made++; }
                if (notes.Count > 0)
                {
                    File.AppendAllLines(k.State, notes);
                    lock (Sync) { k.LostSeen = tot[0]; k.GapsSeen = tot[1]; k.CutThisRun = true; }   // taken up only now a cut is made
                }
            }
            return made;
        }

        private static string CutLine(KeyFiles k, long from, long to, int n, long lost, long gaps, long ba, long tr, long no, bool carried)
        {
            Cut c = new Cut { Seq = k.Cuts.Count + 1, From = from, To = to, N = n, Lost = lost, Gaps = gaps, BidAsk = ba, TickRule = tr, None = no, Carried = carried };
            lock (Sync) { k.Cuts.Add(c); k.CutTo = to; }
            return "cut " + c.Seq + " " + from + " " + to + " " + n + " " + lost + " " + gaps + " " + ba + " " + tr + " " + no + (carried ? " c" : " .");
        }

        // The chunk's message: the same bytes read again make the same message.
        public static string ChunkJson(string key, int seq)
        {
            KeyFiles k; lock (Sync) Keys.TryGetValue(key, out k);
            if (k == null) return null;
            Cut c = k.Cuts.FirstOrDefault(x => x.Seq == seq);
            if (c == null) return null;
            List<TickRec> t = ReadRange(k, c.From, c.To);
            long vol = 0; foreach (TickRec r in t) vol += r.V;
            StringBuilder b = new StringBuilder(256 + t.Count * 32);
            b.Append("{\"v\":1,\"source\":\"chartbridge\",\"bridge\":").Append(CbJson.Str(ChartBridgeServer.Version))
             .Append(",\"pc\":").Append(CbJson.Str(ChartBridgeBars.PcName()))
             .Append(",\"root\":").Append(CbJson.Str(RootOfContract(k.Contract))).Append(",\"contract\":").Append(CbJson.Str(k.Contract))
             .Append(",\"tick\":").Append(CbJson.Num(k.Tick))
             .Append(",\"session\":").Append(CbJson.Str(k.Session))
             .Append(",\"run\":").Append(CbJson.Str(k.Run))
             .Append(",\"seq\":").Append(seq.ToString(Inv))
             .Append(",\"count\":").Append(t.Count.ToString(Inv)).Append(",\"volume\":").Append(vol.ToString(Inv))
             .Append(",\"first\":").Append(t.Count > 0 ? t[0].U.ToString(Inv) : "null")
             .Append(",\"last\":").Append(t.Count > 0 ? t[t.Count - 1].U.ToString(Inv) : "null")
             .Append(",\"lost\":").Append(c.Lost.ToString(Inv)).Append(",\"gaps\":").Append(c.Gaps.ToString(Inv))
             .Append(",\"sides\":{\"bidAsk\":").Append(c.BidAsk.ToString(Inv)).Append(",\"tickRule\":").Append(c.TickRule.ToString(Inv)).Append(",\"none\":").Append(c.None.ToString(Inv)).Append('}')
             .Append(Quotes ? ColsQuotes : ColsPlain);
            AppendTicks(b, t, 0, t.Count, Quotes);
            b.Append("]}");
            return b.ToString();
        }

        // The columns: 0.7.x's four, byte for byte (tickFileQuotes off, the default), or with the bid and ask (tickFileQuotes = on).
        private const string ColsPlain = ",\"cols\":[\"u\",\"p\",\"v\",\"s\"],\"ticks\":[";
        private const string ColsQuotes = ",\"cols\":[\"u\",\"p\",\"v\",\"s\",\"b\",\"a\"],\"ticks\":[";
        // [u,p,v,s], and with quotes (0.8.0, tickFileQuotes = on: the chunks and the day parts) [u,p,v,s,b,a] with null for a bid or
        // ask not known.
        private static void AppendTicks(StringBuilder b, IList<TickRec> t, int i0, int i1, bool quotes)
        {
            for (int i = i0; i < i1; i++)
            {
                if (i > i0) b.Append(',');
                b.Append('[').Append(t[i].U.ToString(Inv)).Append(',').Append(CbJson.Num(t[i].P)).Append(',').Append(t[i].V.ToString(Inv)).Append(',').Append(t[i].S.ToString(Inv));
                if (quotes)
                {
                    b.Append(',').Append(QuoteKnown(t[i].B) ? CbJson.Num(t[i].B) : "null");
                    b.Append(',').Append(QuoteKnown(t[i].A) ? CbJson.Num(t[i].A) : "null");
                }
                b.Append(']');
            }
        }

        // ---------------------------------------------------------- sending (the sender thread)
        private enum Sent2 { Taken, Refused, NoDesk, Failed, Stopped }
        private static volatile bool deskHasNone;
        private static DateTime retryAt = DateTime.MinValue;
        private static volatile string error = "", lastAnswer = "";
        private static readonly object AbortSync = new object();
        private static int stopGen;
        private static HttpWebRequest inFlight;

        // Posts the chunks not taken yet, oldest key and seq first, until one fails. Public for the harness.
        public static int SendChunks(Func<bool> stopping)
        {
            int gen = Volatile.Read(ref stopGen), sent = 0;
            if (deskHasNone && ChartBridgeBars.UtcNow() < retryAt) return 0;
            List<KeyFiles> keys; lock (Sync) keys = Keys.Values.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
            foreach (KeyFiles k in keys)
            {
                List<Cut> cuts; lock (Sync) cuts = k.Cuts.Where(c => !k.Sent.Contains(c.Seq) && !k.Aside.Contains(c.Seq)).OrderBy(c => c.Seq).ToList();
                if (cuts.Count > 0 && !File.Exists(k.Raw)) { RawGone(k, null); continue; }   // review LOW 3: never thrown every loop
                foreach (Cut c in cuts)
                {
                    if (stopping != null && stopping()) return sent;
                    string body;
                    try { body = ChunkJson(k.Key, c.Seq); }
                    catch (Exception ex) { if (File.Exists(k.Raw)) throw; RawGone(k, ex.Message); break; }   // deleted as it was read
                    if (body == null) continue;
                    int code; string answer;
                    Sent2 r = Post("/api/ticks/chunk", body, gen, out code, out answer);
                    if (r == Sent2.Stopped) return sent;
                    if (r == Sent2.Taken)
                    {
                        if (deskHasNone) ChartBridgeServer.Log("The Desk is taking the tick file's chunks again.");
                        deskHasNone = false; error = "";
                        lock (Sync) { k.Sent.Add(c.Seq); LastSent[k.Contract] = k.Session + " #" + c.Seq; }
                        File.AppendAllLines(k.State, new string[] { "sent " + c.Seq });
                        sent++;
                        continue;
                    }
                    if (r == Sent2.Refused)
                    {
                        lock (Sync) k.Aside.Add(c.Seq);
                        File.AppendAllLines(k.State, new string[] { "aside " + c.Seq });
                        ChartBridgeServer.Log("The Desk refused tick chunk " + c.Seq + " of " + k.Key + " (" + code + (answer.Length > 0 ? ": " + answer : "") + "); set aside, its trades stay in the raw file and the final pull covers them");
                        continue;
                    }
                    if (r == Sent2.NoDesk)
                    {
                        if (!deskHasNone) ChartBridgeServer.Log("The Desk has no tick file route yet (POST /api/ticks/chunk answered 404): chunks wait on disk and are offered again every " + (NoDeskRetryMs / 60000) + " minutes");
                        deskHasNone = true; retryAt = ChartBridgeBars.UtcNow().AddMilliseconds(NoDeskRetryMs); error = "The Desk has no tick file route (404)";
                    }
                    else error = "chunk not taken: " + answer;
                    return sent;
                }
            }
            return sent;
        }

        // A key with chunks not sent whose raw file is gone: passed over (the later keys' chunks still go), said once a run.
        private static readonly HashSet<string> RawGoneSaid = new HashSet<string>();
        private static void RawGone(KeyFiles k, string why)
        {
            bool first; lock (Sync) first = RawGoneSaid.Add(k.Key);
            if (!first) return;
            ChartBridgeServer.Log("the tick file for " + k.Key + ": the raw file is gone (" + (why ?? "not in the ticks folder") + "); its chunks not sent are passed over");
        }

        private static async Task<WebResponse> PostAsync(HttpWebRequest req, byte[] bytes)
        {
            using (Stream st = await req.GetRequestStreamAsync()) await st.WriteAsync(bytes, 0, bytes.Length);
            return await req.GetResponseAsync();
        }

        private static readonly Regex DetailRx = new Regex("\"detail\"\\s*:\\s*\"((?:[^\"\\\\]|\\\\.)*)\"");

        private static Sent2 Post(string path, string body, int gen, out int code, out string answer)
        {
            code = 0; answer = "";
            HttpWebRequest req = null;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(body);
                req = (HttpWebRequest)WebRequest.Create(ChartBridgeConfig.DeskUrl + path);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Proxy = null;   // never through a proxy (The Desk refuses one)
                lock (AbortSync) { if (stopGen != gen) return Sent2.Stopped; inFlight = req; }
                Task<WebResponse> call = PostAsync(req, bytes);
                if (!call.Wait(TimeoutMs) && !call.IsCompleted)
                {
                    try { req.Abort(); } catch (Exception) { }
                    Task observed = call.ContinueWith(t => { Exception ignored = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    throw new TimeoutException("The Desk did not answer within " + (TimeoutMs / 1000) + " seconds");
                }
                using (WebResponse res = call.Result)
                using (StreamReader rd = new StreamReader(res.GetResponseStream(), Encoding.UTF8))
                    answer = rd.ReadToEnd();
                code = 200;
                lastAnswer = answer.Length > 300 ? answer.Substring(0, 300) : answer;
                return Sent2.Taken;
            }
            catch (Exception ex)
            {
                Exception e = ex is AggregateException && ex.InnerException != null ? ex.InnerException : ex;
                WebException wex = e as WebException;
                HttpWebResponse res = wex != null ? wex.Response as HttpWebResponse : null;
                code = res != null ? (int)res.StatusCode : 0;
                if (code == 400 || code == 413 || code == 422)
                {
                    try { using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) { Match m = DetailRx.Match(r.ReadToEnd()); if (m.Success) answer = m.Groups[1].Value.Length > 200 ? m.Groups[1].Value.Substring(0, 200) : m.Groups[1].Value; } } catch (Exception) { }
                    return Sent2.Refused;
                }
                if (Volatile.Read(ref stopGen) != gen) return Sent2.Stopped;
                if (code == 404) return Sent2.NoDesk;
                answer = e.Message;
                return Sent2.Failed;
            }
            finally { lock (AbortSync) { if (inFlight == req) inFlight = null; } }
        }

        // ---------------------------------------------------------- 3. the final file
        // tickdays.txt: one line a day: "<key>\t<check>\t<stored>\t<packed>\t<rule>" (check exact, filled, short or failed; stored and
        // packed 0 or 1; rule the check's rule it was made under, TickCheck.Rule, from 0.6.14). A line of 0.6.13 or before has no rule
        // field and reads as rule 1.
        private class DayRec { public string Key, Check; public bool Stored, Packed; public int Rule = TickCheck.Rule; }
        private static readonly Dictionary<string, DayRec> Days = new Dictionary<string, DayRec>();
        private static readonly Dictionary<string, DateTime> RetryAtDay = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, int> TriesDay = new Dictionary<string, int>();
        private static volatile string dayState = "off", lastDay = "";

        // 0.6.14, the check again under the new rule (Anthony 2026-11-03): at EVERY start (LoadDays) each day tickdays.txt notes failed
        // under rule 1 (a line with no rule field: 0.6.13 or before wrote it) whose raw file is in the folder is to be checked again
        // (Recheck); ticks/tickrule.txt ("rule 2", then "recheck <key>" lines) is the record of that list, written again whenever it
        // differs. A listed day is not done: its final pull runs once more (the same windows, the 15 minutes and the 3 tries, again
        // after a restart), the new check's record (rule 2) replaces the failed one, and the key leaves the list. A day checked by
        // 0.6.14 has rule 2, so it is checked again at most once per failed rule 1 record, whatever happens to tickrule.txt; a round
        // trip to 0.6.13 and back (0.6.13 rewrites the day as a four field line) is healed at the next start of 0.6.14 (the PR #79
        // re-review, LOW B). A day whose raw file is gone cannot be checked again and stays failed. A day checked again is sent again
        // as a new set.
        private static readonly HashSet<string> Recheck = new HashSet<string>();
        private static string RuleFile { get { return Path.Combine(Folder, "tickrule.txt"); } }

        private static void LoadDays()
        {
            bool write = false;
            lock (Sync)
            {
                Days.Clear();
                Recheck.Clear();
                if (File.Exists(DaysFile))
                    foreach (string raw in File.ReadAllLines(DaysFile))
                    {
                        string[] f = raw.Split('\t');
                        if (f.Length != 4 && f.Length != 5) continue;
                        int rule = 1;
                        if (f.Length == 5 && !int.TryParse(f[4], NumberStyles.Integer, Inv, out rule)) rule = 1;
                        Days[f[0]] = new DayRec { Key = f[0], Check = f[1], Stored = f[2] == "1", Packed = f[3] == "1", Rule = rule };
                    }
                foreach (DayRec d in Days.Values) if (MayRecheck(d.Key)) Recheck.Add(d.Key);
                // the record: written when it is not there or lists other days (a key checked again or its raw gone is dropped)
                HashSet<string> listed = new HashSet<string>();
                bool there = File.Exists(RuleFile);
                if (there)
                    foreach (string raw in File.ReadAllLines(RuleFile))
                        if (raw.StartsWith("recheck ", StringComparison.Ordinal)) listed.Add(raw.Substring(8).Trim());
                write = !there || !listed.SetEquals(Recheck);
            }
            if (write) SaveRule();
        }
        // Under Sync: failed under rule 1 (before 0.6.14) and its raw file still there.
        private static bool MayRecheck(string key)
        {
            DayRec d;
            return Days.TryGetValue(key, out d) && d.Check == "failed" && d.Rule < 2 && File.Exists(Path.Combine(Folder, BaseOf(key) + ".raw"));
        }
        private static void SaveRule()
        {
            List<string> lines = new List<string> { "rule " + TickCheck.Rule };
            lock (Sync) lines.AddRange(Recheck.OrderBy(x => x, StringComparer.Ordinal).Select(x => "recheck " + x));
            Directory.CreateDirectory(Folder);
            string tmp = RuleFile + ".tmp";
            File.WriteAllLines(tmp, lines.ToArray());
            if (File.Exists(RuleFile)) File.Replace(tmp, RuleFile, null); else File.Move(tmp, RuleFile);
        }
        private static void SaveDays()
        {
            List<string> lines; lock (Sync) lines = Days.Values.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => d.Key + "\t" + d.Check + "\t" + (d.Stored ? "1" : "0") + "\t" + (d.Packed ? "1" : "0") + "\t" + d.Rule.ToString(Inv)).ToList();
            Directory.CreateDirectory(Folder);
            string tmp = DaysFile + ".tmp";
            File.WriteAllLines(tmp, lines.ToArray());
            if (File.Exists(DaysFile)) File.Replace(tmp, DaysFile, null); else File.Move(tmp, DaysFile);
        }

        // Done: recorded in tickdays.txt and not listed to be checked again under the 0.6.14 rule.
        public static bool IsDayDone(string key) { lock (Sync) return Days.ContainsKey(key) && !Recheck.Contains(key); }

        // NinjaTrader's trades of [fromMs, toMs) on its thread: one pass, sides by the stored bid and ask else the tick rule.
        public static object BuildTickDay(Bars bars, long fromMs, long toMs, string contract)
        {
            TickDayBuild d = new TickDayBuild();
            bool quotes = true, hasPrev = false; double prevPrice = 0; int prevSide = 0;
            long hourKey = long.MinValue, offsetTicks = 0;
            long epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).Ticks;
            int n = bars.Count;
            for (int i = 0; i < n; i++)
            {
                DateTime nt = bars.GetTime(i);
                long hk = nt.Ticks / TimeSpan.TicksPerHour;
                if (hk != hourKey) { hourKey = hk; offsetTicks = nt.Ticks - ChartBridgeTime.ToUtc(nt).Ticks; }
                long ms = (nt.Ticks - offsetTicks - epoch) / TimeSpan.TicksPerMillisecond;
                double price = bars.GetClose(i);
                if (ms < fromMs || ms >= toMs || !(price > 0)) { d.Outside++; continue; }
                double bid = double.NaN, ask = double.NaN;
                if (quotes)
                {
                    try { bid = bars.GetBid(i); ask = bars.GetAsk(i); }
                    catch (Exception ex) { quotes = false; bid = double.NaN; ask = double.NaN; d.QuoteError = ex.Message; }
                }
                int method;
                int side = ChartBridgeSides.Classify(price, bid, ask, hasPrev, prevPrice, prevSide, out method);
                if (method == ChartBridgeSides.BidAsk) d.BidAsk++; else if (method == ChartBridgeSides.TickRule) d.TickRule++; else d.None++;
                hasPrev = true; prevPrice = price; prevSide = side;
                // 0.8.0: history's own bid and ask at the trade, carried into the day parts (each NaN when not a usable price); the check
                // never reads them
                d.Ticks.Add(new TickRec { U = ms, P = price, V = bars.GetVolume(i), S = side, M = method, B = QuoteKnown(bid) ? bid : double.NaN, A = QuoteKnown(ask) ? ask : double.NaN, Contract = contract });
            }
            return d;
        }

        // The keys with a raw file whose session has closed and that are not done yet, oldest first.
        public static List<string> DaysToPull(DateTime nowUtc)
        {
            List<string> out1 = new List<string>();
            List<KeyFiles> keys; lock (Sync) keys = Keys.Values.ToList();
            foreach (KeyFiles k in keys.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                if (IsDayDone(k.Key) || !File.Exists(k.Raw)) continue;
                DateTime s;
                if (!DateTime.TryParseExact(k.Session, "yyyy-MM-dd", Inv, DateTimeStyles.None, out s)) continue;
                DateTime ou, cu; ChartBridgeBars.SessionUtc(s, out ou, out cu);
                if (nowUtc < cu.Add(ChartBridgeBars.CloseDelay)) continue;
                DateTime notBefore;
                lock (Sync)
                {
                    int tries; TriesDay.TryGetValue(k.Key, out tries);
                    if (tries >= MaxTries) continue;
                    if (RetryAtDay.TryGetValue(k.Key, out notBefore) && nowUtc < notBefore) continue;
                }
                out1.Add(k.Key);
            }
            return out1;
        }

        private static void LaterDay(string key, string why)
        {
            int n;
            lock (Sync) { TriesDay.TryGetValue(key, out n); TriesDay[key] = ++n; RetryAtDay[key] = ChartBridgeBars.UtcNow().AddMinutes(RetryMinutes); }
            error = key + ": " + why;
            ChartBridgeServer.Log("the tick file for " + key + ": " + why + (n >= MaxTries ? "; tried " + MaxTries + " times, not asked again until ChartBridge restarts" : "; trying again in " + RetryMinutes + " minutes"));
        }

        // Anthony 2026-11-03: he sometimes closes NinjaTrader before 16:15 (e.g. 16:05), so a session's final pull never ran that day.
        // The catch-up: the final pull of a session that has CLOSED (a raw file, not done) may also START on a weekday morning, from
        // ChartBridge's start until 09:15 New York (Monday to Friday; the weekend keeps its own rule). Only this pull: the evening
        // window In1sStartWindow is not widened, and the day's sends keep In1sWindow. A request out at 09:15 is never cut: the gate checks the
        // window only at the moment it would send the request (BarsTicket.MayStart); one already out finishes as any other.
        // MorningStart: when the morning window opens (New York). 00:00 is the behaviour Anthony has today (from ChartBridge's start,
        // any time after midnight); a later start (e.g. 06:00) is this one line once Anthony answers. dayState's text follows it.
        public static TimeSpan MorningStart = new TimeSpan(0, 0, 0);
        public static TimeSpan MorningEnd = new TimeSpan(9, 15, 0);
        public static bool InMorningWindow(DateTime et)
        {
            if (et.DayOfWeek == DayOfWeek.Saturday || et.DayOfWeek == DayOfWeek.Sunday) return false;
            return et.TimeOfDay >= MorningStart && et.TimeOfDay < MorningEnd;
        }
        // When a final pull may start: the evening start window (In1sStartWindow), or a weekday morning in the morning window unless
        // tickFileMorning = off (0.8.0: a PC whose bots trade the overnight session asks NinjaTrader nothing then).
        public static bool InDayStartWindow(DateTime et) { return ChartBridgeBars.In1sStartWindow(et) || (Morning && InMorningWindow(et)); }
        public static string DayWaitText
        {
            get
            {
                if (!Morning) return "waiting: the final pull goes 16:15 to 17:50 ET on weekdays and on the weekend (tickFileMorning = off: no weekday morning catch-up)";
                string morning = MorningStart == TimeSpan.Zero ? "before " + Hm(MorningEnd) : Hm(MorningStart) + " to " + Hm(MorningEnd);
                return "waiting: the final pull goes 16:15 to 17:50 ET on weekdays, " + morning + " ET on weekday mornings, and on the weekend";
            }
        }
        private static string Hm(TimeSpan t) { return t.Hours.ToString("00", Inv) + ":" + t.Minutes.ToString("00", Inv); }
        private static DateTime NowEt() { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ChartBridgeBars.UtcNow(), DateTimeKind.Utc), ChartBridgeTime.Eastern); }

        // On the bars worker, after the 1-minute bars of a pass (until 0.6.15 also after the 1 second bars, and only when those asked
        // nothing that pass): at most one session's final pull, only in InDayStartWindow. Returns true when it asked NinjaTrader.
        public static bool PlanDay(Func<bool> stopping)
        {
            if (!On) { dayState = "off"; return false; }
            DateTime nowUtc = ChartBridgeBars.UtcNow();
            DateTime nowEt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), ChartBridgeTime.Eastern);
            if (!InDayStartWindow(nowEt)) { dayState = DayWaitText; return false; }
            bool morning = !ChartBridgeBars.In1sStartWindow(nowEt);   // the morning catch-up: it must start before 09:15 ET
            ScanFolder();
            List<string> due = DaysToPull(nowUtc);
            if (due.Count == 0) { dayState = "idle"; return false; }
            string key = due[0];
            KeyFiles k; lock (Sync) k = Keys[key];
            Instrument inst = null;
            try { inst = ChartBridgeBars.Lookup(k.Contract); } catch (Exception) { inst = null; }
            if (inst == null || inst.MasterInstrument == null) { LaterDay(key, "NinjaTrader does not know the instrument"); return false; }
            DateTime session = DateTime.ParseExact(k.Session, "yyyy-MM-dd", Inv);
            DateTime openUtc, closeUtc; ChartBridgeBars.SessionUtc(session, out openUtc, out closeUtc);
            TimeZoneInfo ntZone = NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo;
            DateTime fromNt = TimeZoneInfo.ConvertTimeFromUtc(openUtc, ntZone), toNt = TimeZoneInfo.ConvertTimeFromUtc(closeUtc, ntZone);
            long fromMs = (long)Math.Round(ChartBridgeTime.UtcMs(openUtc)), toMs = (long)Math.Round(ChartBridgeTime.UtcMs(closeUtc));
            BarsTicket t = new BarsTicket();
            if (morning) t.MayStart = () => InMorningWindow(NowEt()) && Morning;   // checked by the gate as it sends: none starts at 09:15 or later, or once tickFileMorning = off
            string contract = k.Contract;
            string busy = ChartBridgeServer.GateBars("ticks " + key, inst, fromNt, toNt, ChartBridgeBars.Request1sTimeoutMs, stopping, t, bars => BuildTickDay(bars, fromMs, toMs, contract));
            if (busy != null) { dayState = "waiting for the gate: " + busy; return false; }
            dayState = "asking NinjaTrader: ticks " + key + (morning ? " (the morning catch-up)" : "");
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
            long giveUpMs = (long)ChartBridgeBars.QueueWaitMs + ChartBridgeBars.Request1sTimeoutMs + ChartBridgeServer.AnswerCopyMs + 5000;
            while (!t.Done.Wait(50))
            {
                if (stopping != null && stopping()) { ChartBridgeServer.GateBarsWithdraw(t); return true; }
                if (!t.Started && sw.ElapsedMilliseconds > ChartBridgeBars.QueueWaitMs && ChartBridgeServer.GateBarsWithdraw(t)) { dayState = "waiting for the gate"; return true; }
                if (sw.ElapsedMilliseconds > giveUpMs) { LaterDay(key, "no answer from the gate"); return true; }
            }
            if (t.GateStuck) { dayState = "waiting for the gate: " + t.Error; return true; }
            if (t.NotStarted) { dayState = DayWaitText; return true; }   // the morning window closed while it waited at the gate: nothing went out, not a try
            if (t.Error != null) { LaterDay(key, t.Error); return true; }
            TickDayBuild hist = t.Built as TickDayBuild;
            if (hist == null || hist.Ticks.Count == 0) { LaterDay(key, "NinjaTrader has no trades for it"); return true; }
            if (stopping != null && stopping()) return true;
            FinishDay(k, hist);
            return true;
        }

        // The check, the parts written whole to <key>.day.jsonl, and the record. Public for the harness.
        public static TickCheckResult FinishDay(string key, TickDayBuild hist)
        {
            KeyFiles k; lock (Sync) k = Keys[key];
            return FinishDay(k, hist);
        }

        private static TickCheckResult FinishDay(KeyFiles k, TickDayBuild hist)
        {
            List<TickRec> live = ReadAllLive(k.Key);
            TickCheckResult chk = TickCheck.Compare(live, hist.Ticks, KnownGaps(k), OpenMsOf(k.Session, true), OpenMsOf(k.Session, false));
            long liveLost = 0, liveGaps = 0;
            lock (Sync)
            {
                foreach (Cut c in k.Cuts) if (!c.Carried) { liveLost += c.Lost; liveGaps += c.Gaps; }   // a carried flag is not a second drop
                long[] d = DropsOf(k); liveLost += Math.Max(0, d[0] - k.LostSeen); liveGaps += Math.Max(0, d[1] - k.GapsSeen);   // not on a chunk yet
            }
            List<string> parts = DayParts(k, hist, chk, liveLost, liveGaps);
            string file = Path.Combine(Folder, BaseOf(k.Key) + ".day.jsonl");
            string tmp = file + ".tmp";
            File.WriteAllLines(tmp, parts.ToArray());
            if (File.Exists(file)) File.Delete(file);
            File.Move(tmp, file);
            // A new set of the day (the PR #79 review, LOW 2): its progress and the day's earlier sets set aside (.refused, .unstored:
            // the same day's earlier set, now replaced) go, and the resend timer of the file starts again.
            foreach (string old in new[] { ".day.sent", ".day.jsonl.refused", ".day.jsonl.unstored" })
                try { File.Delete(Path.Combine(Folder, BaseOf(k.Key) + old)); } catch (Exception) { }
            bool again;
            lock (Sync)
            {
                DayAgainAt.Remove(file); DayAgainTries.Remove(file); AsideFailed.Remove(file);
                Days[k.Key] = new DayRec { Key = k.Key, Check = chk.Status, Stored = false, Packed = false, Rule = TickCheck.Rule }; again = Recheck.Remove(k.Key);
            }
            SaveDays();
            if (again) SaveRule();
            RecountDisk();
            lastDay = k.Key + ": " + chk.Status + ", live " + chk.LiveTicks + " trades, history " + chk.HistTicks + " (live missed " + chk.TicksLiveMissed + " in " + chk.SecondsLiveMissed +
                      " seconds, history short " + chk.TicksHistShort + " in " + chk.SecondsHistShort + " seconds), history share " + ShareText(chk) + ", " + chk.Holes.Count + " hole(s), " + parts.Count + " parts" +
                      (again ? ", checked again under the 0.6.14 rule" : "");
            ChartBridgeServer.Log("the tick file for " + lastDay + (chk.Passed ? "; queued for The Desk" : "; the check FAILED (no history, or history under " + TickCheck.ThinSharePercent + " percent of the live trades): sent marked failed, the raw file is kept until Anthony rules"));
            dayState = "idle";
            return chk;
        }

        // The session's open (18:00 New York the evening before) or close (17:00, SessionUtc: no early closes) in UTC ms, or
        // long.MinValue when the session cannot be read.
        private static long OpenMsOf(string session, bool open)
        {
            DateTime s;
            if (!DateTime.TryParseExact(session, "yyyy-MM-dd", Inv, DateTimeStyles.None, out s)) return long.MinValue;
            DateTime ou, cu; ChartBridgeBars.SessionUtc(s, out ou, out cu);
            return (long)Math.Round(ChartBridgeTime.UtcMs(open ? ou : cu));
        }

        private static string ShareText(TickCheckResult chk)
        {
            return double.IsNaN(chk.HistoryShare) ? "not known (no live trade in the span)" : (Math.Round(chk.HistoryShare * 100, 1)).ToString("0.0", Inv) + " percent";
        }

        // The live capture gaps ChartBridge knows of (0.6.14), for the check's covered span: for each chunk that took drops (its
        // lost or gaps above 0, its carried chunks too: a dropped trade or a feed drop may sit anywhere in them) the span from the
        // last live trade of the chunk before it (long.MinValue when none) to the first live trade of the chunk after it
        // (long.MaxValue when none); and when drops wait for a cut not made yet, from the last cut trade to long.MaxValue.
        private static List<long[]> KnownGaps(KeyFiles k)
        {
            List<Cut> cuts; long pending;
            lock (Sync)
            {
                cuts = k.Cuts.OrderBy(c => c.Seq).ToList();
                long[] d = DropsOf(k); pending = Math.Max(0, d[0] - k.LostSeen) + Math.Max(0, d[1] - k.GapsSeen);
            }
            List<long[]> gaps = new List<long[]>();
            for (int i = 0; i < cuts.Count; i++)
            {
                if (cuts[i].Lost <= 0 && cuts[i].Gaps <= 0) continue;
                long a = i > 0 ? EdgeU(k, cuts[i - 1], false) : long.MinValue, b = i + 1 < cuts.Count ? EdgeU(k, cuts[i + 1], true) : long.MaxValue;
                gaps.Add(new long[] { a, b });
            }
            if (pending > 0) gaps.Add(new long[] { cuts.Count > 0 ? EdgeU(k, cuts[cuts.Count - 1], false) : long.MinValue, long.MaxValue });
            return gaps;
        }
        // The first (lowest) or last (highest) trade time of a cut; an open end when it has none.
        private static long EdgeU(KeyFiles k, Cut c, bool first)
        {
            List<TickRec> t = ReadRange(k, c.From, c.To);
            if (t.Count == 0) return first ? long.MaxValue : long.MinValue;
            return first ? t.Min(x => x.U) : t.Max(x => x.U);
        }

        public static List<string> DayParts(string key, TickDayBuild hist, TickCheckResult chk, string set)
        {
            KeyFiles k; lock (Sync) k = Keys[key];
            return DayParts(k, hist, chk, 0, 0, set);
        }

        private static List<string> DayParts(KeyFiles k, TickDayBuild hist, TickCheckResult chk, long liveLost, long liveGaps, string set = null)
        {
            set = set ?? NewId();
            bool quotes = Quotes;   // read once: every part of a set has the same columns
            List<TickRec> t = hist.Ticks;
            long vol = 0; foreach (TickRec r in t) vol += r.V;
            string method = hist.BidAsk > 0 && hist.TickRule == 0 ? "bidAsk" : hist.BidAsk == 0 && hist.TickRule > 0 ? "tickRule" : hist.BidAsk > 0 ? "mixed" : "none";
            StringBuilder c = new StringBuilder();
            c.Append("{\"status\":").Append(CbJson.Str(chk.Status))
             .Append(",\"liveTicks\":").Append(chk.LiveTicks).Append(",\"liveVolume\":").Append(chk.LiveVolume)
             .Append(",\"histTicks\":").Append(chk.HistTicks).Append(",\"histVolume\":").Append(chk.HistVolume)
             .Append(",\"secondsLiveMissed\":").Append(chk.SecondsLiveMissed).Append(",\"ticksLiveMissed\":").Append(chk.TicksLiveMissed)
             .Append(",\"secondsHistShort\":").Append(chk.SecondsHistShort).Append(",\"ticksHistShort\":").Append(chk.TicksHistShort)
             .Append(",\"liveLost\":").Append(liveLost).Append(",\"liveGaps\":").Append(liveGaps)
             .Append(",\"rule\":").Append(TickCheck.Rule)
             .Append(",\"coveredSeconds\":").Append(chk.CoveredSeconds).Append(",\"spanWhole\":").Append(chk.SpanWhole ? "true" : "false")
             .Append(",\"coveredLive\":").Append(chk.CoveredLive).Append(",\"coveredHist\":").Append(chk.CoveredHist)
             .Append(",\"historyShare\":").Append(double.IsNaN(chk.HistoryShare) ? "null" : CbJson.Num(Math.Round(chk.HistoryShare, 4)))
             .Append(",\"holes\":[");
            for (int i = 0; i < chk.Holes.Count; i++)
            {
                if (i > 0) c.Append(',');
                c.Append("{\"from\":").Append(chk.Holes[i][0]).Append(",\"to\":").Append(chk.Holes[i][1]).Append(",\"live\":").Append(chk.Holes[i][2])
                 .Append(",\"inGap\":").Append(chk.Holes[i][3] != 0 ? "true" : "false").Append('}');
            }
            c.Append("],\"detail\":[");
            for (int i = 0; i < chk.Detail.Count; i++)
            {
                if (i > 0) c.Append(',');
                c.Append("{\"t\":").Append(chk.Detail[i][0]).Append(",\"live\":").Append(chk.Detail[i][1]).Append(",\"hist\":").Append(chk.Detail[i][2]).Append('}');
            }
            c.Append("]}");
            int per = Math.Max(1, PartMaxTicks), count = Math.Max(1, (t.Count + per - 1) / per);
            List<string> parts = new List<string>();
            for (int p = 0; p < count; p++)
            {
                StringBuilder b = new StringBuilder(1024 + per * 32);
                b.Append("{\"v\":1,\"source\":\"chartbridge\",\"bridge\":").Append(CbJson.Str(ChartBridgeServer.Version))
                 .Append(",\"pc\":").Append(CbJson.Str(ChartBridgeBars.PcName()))
                 .Append(",\"root\":").Append(CbJson.Str(RootOfContract(k.Contract))).Append(",\"contract\":").Append(CbJson.Str(k.Contract))
                 .Append(",\"tick\":").Append(CbJson.Num(k.Tick))
                 .Append(",\"session\":").Append(CbJson.Str(k.Session))
                 .Append(",\"set\":").Append(CbJson.Str(set))
                 .Append(",\"part\":").Append((p + 1).ToString(Inv)).Append(",\"parts\":").Append(count.ToString(Inv))
                 .Append(",\"setTicks\":").Append(t.Count.ToString(Inv)).Append(",\"setVolume\":").Append(vol.ToString(Inv))
                 .Append(",\"first\":").Append(t.Count > 0 ? t[0].U.ToString(Inv) : "null")
                 .Append(",\"last\":").Append(t.Count > 0 ? t[t.Count - 1].U.ToString(Inv) : "null")
                 .Append(",\"check\":").Append(c.ToString())
                 .Append(",\"sides\":{\"method\":").Append(CbJson.Str(method)).Append(",\"bidAsk\":").Append(hist.BidAsk.ToString(Inv))
                 .Append(",\"tickRule\":").Append(hist.TickRule.ToString(Inv)).Append(",\"none\":").Append(hist.None.ToString(Inv)).Append('}')
                 .Append(quotes ? ColsQuotes : ColsPlain);
                AppendTicks(b, t, p * per, Math.Min(t.Count, (p + 1) * per), quotes);   // 0.8.0: with tickFileQuotes = on, history's bid and ask carried (null when not known), never checked
                b.Append("],\"complete\":true}");
                parts.Add(b.ToString());
            }
            return parts;
        }

        private static readonly Regex StoredRx = new Regex("\"stored\"\\s*:\\s*true"), PackedRx = new Regex("\"packed\"\\s*:\\s*true");

        // Sends the days waiting (their parts in order, from the first not taken), only in the evening window (In1sWindow). When The Desk
        // answers the last part: stored noted; the raw deleted only when the check passed and the answer says stored and packed.
        public static int SendDays(Func<bool> stopping)
        {
            DateTime nowUtc = ChartBridgeBars.UtcNow();
            if (!ChartBridgeBars.In1sWindow(TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), ChartBridgeTime.Eastern))) return 0;
            if (deskHasNone && nowUtc < retryAt) return 0;
            int gen = Volatile.Read(ref stopGen), sent = 0;
            if (!Directory.Exists(Folder)) return 0;
            foreach (string file in Directory.GetFiles(Folder, "*.day.jsonl").OrderBy(x => x, StringComparer.Ordinal))
            {
                DateTime notBefore;
                lock (Sync) if (DayAgainAt.TryGetValue(file, out notBefore) && nowUtc < notBefore) continue;   // not stored last time: later
                lock (Sync) if (AsideFailed.Contains(file)) continue;   // could not be set aside: never sent again this run (no loop)
                if (!File.Exists(file)) continue;   // review D7: pruned (an other root's) since the folder was read
                if (IsHeldBase(Path.GetFileName(file).Substring(0, Path.GetFileName(file).Length - ".day.jsonl".Length))) continue;   // 0.9.3 (N1): a day held by the guard is the prune's, never sent
                string progress = file.Substring(0, file.Length - ".jsonl".Length) + ".sent";
                List<string> lines = File.ReadAllLines(file).Where(x => x.Trim().Length > 0).ToList();
                int next = File.Exists(progress) ? File.ReadAllLines(progress).Count(x => x.Trim().Length > 0) : 0;
                string key = DayKeyOf(file);
                while (next < lines.Count)
                {
                    if (stopping != null && stopping()) return sent;
                    int code; string answer;
                    Sent2 r = Post("/api/ticks/day", lines[next], gen, out code, out answer);
                    if (r == Sent2.Stopped) return sent;
                    if (r == Sent2.Taken)
                    {
                        deskHasNone = false; error = "";
                        next++; sent++;
                        File.AppendAllText(progress, next.ToString(Inv) + Environment.NewLine);
                        if (next >= lines.Count) DayTaken(key, file, progress, StoredRx.IsMatch(answer), PackedRx.IsMatch(answer));
                        continue;
                    }
                    if (r == Sent2.Refused)
                    {
                        ChartBridgeServer.Log("The Desk refused part " + (next + 1) + " of the tick file for " + key + " (" + code + (answer.Length > 0 ? ": " + answer : "") + "); the day is set aside (" + Path.GetFileName(file) + ".refused), the raw file is kept");
                        SetAside(key, file, ".refused", progress);
                        if (RootOfFile(Path.GetFileName(file)) != Root) PruneOthers();   // review D7: an other root's refused day goes at once
                        break;
                    }
                    if (r == Sent2.NoDesk) { deskHasNone = true; retryAt = nowUtc.AddMilliseconds(NoDeskRetryMs); error = "The Desk has no tick file route (404)"; }
                    else error = "day part not taken: " + answer;
                    return sent;
                }
            }
            return sent;
        }

        // A day file set aside (the PR #79 review, LOW 2): an older file under the target name is deleted first (an earlier set of
        // the same day), then the file is moved. When that cannot be done the file stays, is not sent again while ChartBridge runs
        // (AsideFailed: never a send every 10 s), and the Output window and lastError say so.
        private static readonly HashSet<string> AsideFailed = new HashSet<string>();
        private static void SetAside(string key, string file, string suffix, string progress)
        {
            string to = file + suffix;
            try { if (File.Exists(to)) File.Delete(to); File.Move(file, to); }
            catch (Exception ex)
            {
                lock (Sync) AsideFailed.Add(file);
                error = key + ": the day file could not be set aside as " + Path.GetFileName(to) + " (" + ex.Message + "); not sent again until ChartBridge restarts";
                ChartBridgeServer.Log("the tick file for " + error);
            }
            if (progress != null) try { File.Delete(progress); } catch (Exception) { }
        }

        private static string DayKeyOf(string file)
        {
            string b = Path.GetFileName(file);
            b = b.Substring(0, b.Length - ".day.jsonl".Length);
            lock (Sync) foreach (KeyFiles k in Keys.Values) if (BaseOf(k.Key) == b) return k.Key;
            return guardOff ? b : KeyOfBase(b);   // 0.9.3 (the review, N1): with the guard on a day file not registered gets its key; off, 0.9.2's base
        }

        // A day whose last part was answered without "stored":true is kept and sent again from its first part (The Desk ignores the
        // parts it has) after RetryMinutes, MaxTries times; then it is set aside (.day.jsonl.unstored, kept) and /diag says so. The day
        // file is deleted only after "stored":true.
        private static readonly Dictionary<string, DateTime> DayAgainAt = new Dictionary<string, DateTime>();
        private static readonly Dictionary<string, int> DayAgainTries = new Dictionary<string, int>();

        private static void DayTaken(string key, string file, string progress, bool stored, bool packed)
        {
            DayRec d;
            lock (Sync) { if (!Days.TryGetValue(key, out d)) { d = new DayRec { Key = key, Check = "failed", Rule = TickCheck.Rule }; Days[key] = d; } d.Stored = stored; d.Packed = packed; }
            SaveDays();
            if (!stored)
            {
                int tries;
                lock (Sync) { DayAgainTries.TryGetValue(file, out tries); DayAgainTries[file] = ++tries; DayAgainAt[file] = ChartBridgeBars.UtcNow().AddMinutes(RetryMinutes); }
                try { File.Delete(progress); } catch (Exception) { }
                if (tries >= MaxTries)
                {
                    SetAside(key, file, ".unstored", null);
                    lock (Sync) { DayAgainAt.Remove(file); DayAgainTries.Remove(file); }
                    error = key + ": The Desk took every part but did not store the day, " + tries + " times; set aside (" + Path.GetFileName(file) + ".unstored), the raw file is kept";
                    ChartBridgeServer.Log("the tick file for " + error);
                }
                else ChartBridgeServer.Log("The Desk took the tick file for " + key + " but did not store it; the day file is kept and sent again in " + RetryMinutes + " minutes (try " + tries + " of " + MaxTries + "), the raw file is kept");
                return;
            }
            lock (Sync) { DayAgainAt.Remove(file); DayAgainTries.Remove(file); }
            bool passed = TickCheck.IsPassed(d.Check);
            // Stored, passed, not packed yet: the day's last part is kept (<base>.day.last, one part, at most PartMaxTicks trades, counted
            // in the folder's size against tickFileMaxMB) so it can be sent again later to learn "packed" (AskPacked). The rest of the
            // day file goes as before.
            if (passed && !packed)
            {
                try
                {
                    string lastPart = File.ReadAllLines(file).LastOrDefault(x => x.Trim().Length > 0);
                    if (lastPart != null)
                    {
                        string lp = LastPartFile(key); File.WriteAllText(lp + ".tmp", lastPart); if (File.Exists(lp)) File.Delete(lp); File.Move(lp + ".tmp", lp);
                        lock (Sync) AskedDay[key] = EtToday();
                        File.WriteAllText(AskedFile(key), EtToday());   // The Desk just answered: the first ask is the next New York day
                    }
                }
                catch (Exception ex) { error = key + ": the day's last part could not be kept: " + ex.Message; ChartBridgeServer.Log("the tick file for " + error); }
            }
            try { File.Delete(file); File.Delete(progress); } catch (Exception) { }
            RecountDisk();
            if (stored && packed && passed) DeleteRaw(key);
            else ChartBridgeServer.Log("The Desk " + (stored ? "stored" : "took") + " the tick file for " + key + "; the raw file is kept (" + (!passed ? "the check failed: until Anthony rules" : !packed ? "not packed yet" : "not stored") + ")");
        }

        // ---------------------------------------------------------- the raw deleted once packed (2026-11-03)
        // A day stored and passed but not packed keeps its raw and its last part (<base>.day.last). At most once a New York day, in the
        // final pull's windows (InPackAskWindow: the evening window, In1sWindow, or a weekday morning before 09:15), the last part is sent to
        // /api/ticks/day again: The Desk ignores the part (it has the set) and answers the day's stored and packed state now. Stored and
        // packed: the raw, its state and the last part are deleted and the day noted packed in tickdays.txt. A failed day is never
        // asked (it never packs; its raw stays until Anthony rules). 404 keeps everything and asks again when the route is tried again
        // (NoDeskRetryMs); a time-out or another failure keeps everything and asks nothing more for RetryMinutes; a refusal keeps
        // everything and asks again the next day.
        private static DateTime packAgainAt = DateTime.MinValue;   // after a failure (a time-out, The Desk down): no ask before then
        // Review LOW 4: the New York date each day was last asked, in memory as well as in <base>.day.asked, so a failed write of
        // that file never makes a send every loop (at most once a day while ChartBridge runs; the file carries it over a restart).
        private static readonly Dictionary<string, string> AskedDay = new Dictionary<string, string>();
        private static void NoteAsked(string key, string day)
        {
            lock (Sync) AskedDay[key] = day;
            try { File.WriteAllText(AskedFile(key), day); } catch (Exception) { }
        }
        public static string LastPartFile(string key) { return Path.Combine(Folder, BaseOf(key) + ".day.last"); }
        private static string AskedFile(string key) { return Path.Combine(Folder, BaseOf(key) + ".day.asked"); }
        private static string EtToday() { return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(ChartBridgeBars.UtcNow(), DateTimeKind.Utc), ChartBridgeTime.Eastern).ToString("yyyy-MM-dd", Inv); }
        public static bool InPackAskWindow(DateTime et) { return ChartBridgeBars.In1sWindow(et) || InMorningWindow(et); }

        // Review LOW 3: the files go first and the key last, all under Sync, so the bars worker's ScanFolder (PlanDay) can never
        // register the key again from a state file still there (a ghost in /diag, a "bars error", a chunk that cannot be read). The
        // raw goes first and the state last: a crash part way leaves a state with no raw, of a day tickdays.txt already notes packed
        // (it is saved before this), which ScanFolder never registers and finishes deleting (DeleteFiles).
        public static Action DeleteStepForHarness;   // the harness only: runs between the files and the key (a ScanFolder there)
        private static void DeleteRaw(string key)
        {
            string why = DeleteFiles(key, true);
            RecountDisk();
            if (IsHeld(why)) return;   // 0.9.3: kept, said by the guard (NoteHeld)
            if (why != null) ChartBridgeServer.Log("could not delete the raw ticks of " + key + ": " + why);
            else ChartBridgeServer.Log("The Desk stored and packed the tick file for " + key + "; the raw file is deleted" + DeletedWords());
        }
        // Deletes the raw, the last part, the asked file and the state (last), then forgets the key. Returns null, or why not.
        // 0.9.3: the raw and the state only with an archive receipt each (Guard, read outside the lock: a sha256 of a whole raw
        // file takes a moment, and the writer must never wait for it), and each still as it was checked (SameAsChecked, inside
        // the lock); else nothing is deleted, the key is forgotten (ScanFolder tries again at each look: the day is noted packed)
        // and the answer starts with HeldMark.
        private static string DeleteFiles(string key, bool hook)
        {
            string raw, state;
            lock (Sync)
            {
                KeyFiles k0; Keys.TryGetValue(key, out k0);
                string b0 = Path.Combine(Folder, BaseOf(key));
                raw = k0 != null ? k0.Raw : b0 + ".raw"; state = k0 != null ? k0.State : b0 + ".state";
            }
            Dictionary<string, Checked> checkedAs = new Dictionary<string, Checked>(StringComparer.Ordinal);
            string held = Guard(new[] { raw, state }, checkedAs);
            Action g = GuardStepForHarness; if (g != null) g();
            lock (Sync)
            {
                AskedDay.Remove(key);
                KeyFiles k; Keys.TryGetValue(key, out k);
                string b = Path.Combine(Folder, BaseOf(key));
                if (k != null) { raw = k.Raw; state = k.State; } else { raw = b + ".raw"; state = b + ".state"; }
                if (held == null) held = ChangedSinceChecked(new[] { raw, state }, checkedAs);
                long rawBytes = SizeOf(raw);
                bool hadGuarded = File.Exists(raw) || File.Exists(state);
                if (held == null)
                {
                    try { foreach (string f in new[] { raw, LastPartFile(key), AskedFile(key), state }) if (File.Exists(f)) File.Delete(f); }
                    catch (Exception ex) { return ex.Message; }
                    finally
                    {
                        Action h = DeleteStepForHarness;
                        if (hook && h != null) h();
                        Keys.Remove(key);
                    }
                    NoteDeleted(BaseOf(key), key, "raw-deleted", null, rawBytes, hadGuarded);
                    return null;
                }
                Keys.Remove(key);
            }
            NoteHeld(BaseOf(key), key, "packed", "The Desk stored and packed it", held, "packed", SizeOf(raw));
            return HeldMark + held;
        }

        // On the sender thread. Returns how many days were asked.
        public static int AskPacked(Func<bool> stopping)
        {
            DateTime nowUtc = ChartBridgeBars.UtcNow();
            DateTime nowEt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(nowUtc, DateTimeKind.Utc), ChartBridgeTime.Eastern);
            if (!InPackAskWindow(nowEt)) return 0;
            if (deskHasNone && nowUtc < retryAt) return 0;
            lock (Sync) if (nowUtc < packAgainAt) return 0;
            string today = nowEt.ToString("yyyy-MM-dd", Inv);
            List<DayRec> waiting;
            lock (Sync) waiting = Days.Values.Where(d => d.Stored && !d.Packed && TickCheck.IsPassed(d.Check)).OrderBy(d => d.Key, StringComparer.Ordinal).ToList();
            int gen = Volatile.Read(ref stopGen), asked = 0;
            foreach (DayRec d in waiting)
            {
                if (stopping != null && stopping()) return asked;
                string lp = LastPartFile(d.Key), af = AskedFile(d.Key);
                if (!File.Exists(lp)) continue;   // a day stored before this release: no part to send again (its raw stays; rawOld lists it)
                string last = "", mem;
                try { if (File.Exists(af)) last = File.ReadAllText(af).Trim(); } catch (Exception) { last = ""; }
                lock (Sync) if (!AskedDay.TryGetValue(d.Key, out mem)) mem = "";
                if (last == today || mem == today) continue;   // at most once a New York day
                string line = File.ReadAllText(lp).Trim();
                int code; string answer;
                Sent2 r = Post("/api/ticks/day", line, gen, out code, out answer);
                if (r == Sent2.Stopped) return asked;
                if (r == Sent2.NoDesk) { deskHasNone = true; retryAt = nowUtc.AddMilliseconds(NoDeskRetryMs); error = "The Desk has no tick file route (404)"; return asked; }
                if (r == Sent2.Failed) { lock (Sync) packAgainAt = nowUtc.AddMinutes(RetryMinutes); error = d.Key + ": asking whether the day is packed: " + answer; return asked; }
                asked++;
                if (r == Sent2.Refused)
                {
                    NoteAsked(d.Key, today);
                    ChartBridgeServer.Log("The Desk refused the tick file's last part for " + d.Key + " sent again (" + code + (answer.Length > 0 ? ": " + answer : "") + "); the raw file is kept, asked again tomorrow");
                    continue;
                }
                deskHasNone = false;
                bool stored = StoredRx.IsMatch(answer), packed = PackedRx.IsMatch(answer);
                if (stored && packed)
                {
                    lock (Sync) d.Packed = true;
                    SaveDays();
                    DeleteRaw(d.Key);
                    continue;
                }
                NoteAsked(d.Key, today);
                RecountDisk();
                if (!stored) ChartBridgeServer.Log("The Desk answered the tick file's last part for " + d.Key + " without stored; the raw file is kept, asked again tomorrow");
            }
            return asked;
        }

        // ---------------------------------------------------------- the folder (the sender thread and the bars worker)
        // Review LOW 3: a state file is not registered when its day is noted packed in tickdays.txt (a delete cut short: its files
        // are deleted now) or when its raw file is gone; a state file deleted while it is read is passed over. Only a passed day
        // (exact, filled or short) noted packed is deleted: a failed day keeps its raw until Anthony rules, even if tickdays.txt says packed.
        // A delete that fails is said once a run for each key (ScanDeleteSaid), not every look at the folder.
        private static readonly HashSet<string> ScanDeleteSaid = new HashSet<string>();
        private static void ScanFolder()
        {
            if (!Directory.Exists(Folder)) return;
            foreach (string st in Directory.GetFiles(Folder, "*.state"))
            {
                string name = Path.GetFileNameWithoutExtension(st);
                bool known; lock (Sync) known = Keys.Values.Any(k => BaseOf(k.Key) == name);
                if (known) continue;
                string session = null, contract = null;
                try
                {
                    foreach (string raw in File.ReadAllLines(st))
                    {
                        if (raw.StartsWith("session ", StringComparison.Ordinal)) session = raw.Substring(8).Trim();
                        else if (raw.StartsWith("contract ", StringComparison.Ordinal)) contract = raw.Substring(9).Trim();
                    }
                }
                catch (Exception) { continue; }   // deleted (or locked) as it was read: looked at again next time
                if (session == null || contract == null) continue;
                string key = KeyOf(session, contract);
                bool packed; lock (Sync) { DayRec d; packed = Days.TryGetValue(key, out d) && d.Packed && TickCheck.IsPassed(d.Check); }
                if (packed)
                {
                    string why = DeleteFiles(key, false);
                    RecountDisk();
                    if (IsHeld(why)) continue;   // 0.9.3: kept until the archive holds its copy; tried again at the next look
                    if (why == null) ChartBridgeServer.Log("the tick file for " + key + " is packed: its files left from a delete cut short are deleted" + DeletedWords());
                    else
                    {
                        bool first; lock (Sync) first = ScanDeleteSaid.Add(key);
                        if (first) ChartBridgeServer.Log("could not delete the files left of the packed tick file for " + key + ": " + why + " (tried again at each look at the folder, said once)");
                    }
                    continue;
                }
                if (!File.Exists(Path.Combine(Folder, name + ".raw"))) continue;
                // 0.9.3: another root's day due to be pruned is the prune's (PruneOthers), not registered again while the guard holds
                // it (its old final pull is never asked again); with rawGuard = off it is pruned at the next cut, as in 0.9.2
                if (!guardOff && RootOfFile(name) != null && RootOfFile(name) != Root && PruneWhy(name, EtTodayDate()) != null) continue;
                FilesOf(session, contract, 0, false);
            }
        }

        // ---------------------------------------------------------- review D7: the other roots' files pruned
        // A root other than NQ never keeps (a) a day The Desk refused (<base>.day.jsonl.refused: an older Desk that does not take the
        // root, or a part it cannot read; it is never sent again without a hand fix, so its raw would stay for good) or (b) any file of
        // a session more than OtherKeepDays (14) New York days old (a day failed, never packed, from before The Desk took the root).
        // Every file of that session and contract goes (the raw, the state, the day files, the last part), the key is forgotten, and
        // the Output window says so, once a key. tickdays.txt keeps its record. NQ is never pruned. On the sender thread at every cut,
        // and at once after an other root's day is set aside as refused. Returns how many keys were pruned. Public for the harness.
        public static int PruneOthers()
        {
            if (!Directory.Exists(Folder)) return 0;
            DateTime today = EtTodayDate();
            if (today == DateTime.MinValue) return 0;
            Dictionary<string, string> why = new Dictionary<string, string>(StringComparer.Ordinal);   // base -> why
            string[] files;
            try { files = Directory.GetFiles(Folder); } catch (Exception) { return 0; }
            foreach (string f in files)
            {
                string name = Path.GetFileName(f);
                Match m = FileRx.Match(name);
                if (!m.Success || m.Groups[2].Value.ToUpperInvariant() == Root) continue;
                string b = name.Substring(0, name.IndexOf('.') < 0 ? name.Length : name.IndexOf('.'));
                if (why.ContainsKey(b)) continue;
                string w = PruneWhy(b, today);
                if (w != null) why[b] = w;
            }
            int n = 0;
            foreach (KeyValuePair<string, string> kv in why.OrderBy(x => x.Key, StringComparer.Ordinal))
            {
                string b = kv.Key, err = null, key = guardOff ? b : KeyOfBase(b);   // off: 0.9.2's words (the base when not registered)
                // 0.9.3: every file of the session and contract that holds trades needs its archive receipt first (read outside the
                // lock); without one nothing of it is deleted, and it is tried again at the next cut
                string[] mine = files.Where(f => Path.GetFileName(f).StartsWith(b + ".", StringComparison.Ordinal)).ToArray();
                Dictionary<string, Checked> checkedAs = new Dictionary<string, Checked>(StringComparer.Ordinal);
                string held = Guard(mine, checkedAs);
                Action g = GuardStepForHarness; if (g != null) g();
                long rawBytes = SizeOf(Path.Combine(Folder, b + ".raw"));
                bool hadGuarded = mine.Any(f => Guarded(f) && File.Exists(f));
                lock (Sync)
                {
                    KeyFiles k = Keys.Values.FirstOrDefault(x => BaseOf(x.Key) == b);
                    if (k != null) key = k.Key;
                    if (held == null) held = ChangedSinceChecked(mine, checkedAs);
                    if (held == null)
                        foreach (string f in mine)
                        {
                            try { if (File.Exists(f)) File.Delete(f); } catch (Exception ex) { err = ex.Message; }
                        }
                    if (k != null) { Keys.Remove(k.Key); AskedDay.Remove(k.Key); }
                    if (held == null && err == null) PrunedSaid.Remove(b);
                }
                string word = kv.Value.StartsWith("The Desk refused", StringComparison.Ordinal) ? "refused" : "old";
                if (held != null) { NoteHeld(b, key, "prune", kv.Value, held, word, rawBytes); continue; }
                if (err == null)
                {
                    n++; Interlocked.Increment(ref pruned);
                    NoteDeleted(b, key, "pruned", word, rawBytes, hadGuarded);
                    ChartBridgeServer.Log("the tick file for " + key + ": its files are deleted (" + kv.Value + "): a root other than NQ keeps no day The Desk refused and nothing older than " + OtherKeepDays + " days, so it never takes NQ's room" + DeletedWords());
                }
                else
                {
                    bool first; lock (Sync) first = PrunedSaid.Add(b);
                    if (first) ChartBridgeServer.Log("the tick file for " + key + ": its files could not all be deleted (" + kv.Value + "): " + err + " (tried again at every cut, said once)");
                }
            }
            if (why.Count > 0) RecountDisk();
            return n;
        }
        // Why another root's session and contract (its file base) is due to be pruned, or null: The Desk refused its day, or its
        // session is more than OtherKeepDays New York days old. NQ is never pruned.
        private static string PruneWhy(string b, DateTime today)
        {
            Match m = FileRx.Match(b ?? "");
            if (!m.Success || m.Groups[2].Value.ToUpperInvariant() == Root) return null;
            DateTime s;
            if (!DateTime.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", Inv, DateTimeStyles.None, out s)) return null;
            int age = (int)(today - s.Date).TotalDays;
            if (File.Exists(Path.Combine(Folder, b + ".day.jsonl.refused"))) return "The Desk refused its day";
            if (age > OtherKeepDays) return "its session is " + age + " days old (an other root keeps " + OtherKeepDays + ")";
            return null;
        }
        private static DateTime EtTodayDate()
        {
            DateTime today;
            return DateTime.TryParseExact(EtToday(), "yyyy-MM-dd", Inv, DateTimeStyles.None, out today) ? today : DateTime.MinValue;
        }
        private static readonly HashSet<string> PrunedSaid = new HashSet<string>();

        // diskBytes counts every file of the folder (the raw files, the states and the .day.jsonl files waiting): counted again at
        // every cut, after a day file is written and after files are deleted; the writer adds what it appends in between.
        // 0.9.3: the held files (the raw guard) are counted apart (heldBytes), never against tickFileMaxMB: the guard never costs the
        // capture a trade; their own cap and the drive's free space raise an alert instead (GuardAfterCount).
        private static void RecountDisk()
        {
            long o, h; HashSet<string> hb, seen; bool listed;
            long n = FolderBytes(out o, out h, out hb, out seen, out listed);
            Interlocked.Exchange(ref diskBytes, n); Interlocked.Exchange(ref otherBytes, o); Interlocked.Exchange(ref heldBytes, h);
            GuardAfterCount(hb, seen, listed);
        }

        private static long FolderBytes() { long o, h; HashSet<string> hb, s; bool l; return FolderBytes(out o, out h, out hb, out s, out l); }
        // The folder's bytes, and of them (other) the files of a root other than NQ (review D7: by the file's name, <session>_<root>_...).
        // 0.9.3: less the held files (held: their bytes; seen: the held bases with a file in the folder; listed: the folder was read).
        private static long FolderBytes(out long other, out long held, out HashSet<string> hb, out HashSet<string> seen, out bool listed)
        {
            long n = 0; other = 0; held = 0; seen = new HashSet<string>(StringComparer.Ordinal); listed = false;
            lock (HeldSync) hb = new HashSet<string>(HeldBases.Keys, StringComparer.Ordinal);
            try
            {
                if (Directory.Exists(Folder))
                {
                    foreach (string f in Directory.GetFiles(Folder))
                    {
                        long len = new FileInfo(f).Length;
                        string nm = Path.GetFileName(f), bs = BaseOfName(nm);
                        if (bs != null && hb.Contains(bs)) { held += len; seen.Add(bs); continue; }
                        n += len;
                        string r = RootOfFile(nm);
                        if (r != null && r != Root) other += len;
                    }
                    listed = true;
                }
            }
            catch (Exception) { }
            return n;
        }
        // The root of a file of a session and contract ("2026-12-08_ES_12-26.raw" is ES), or null for a file of the folder itself.
        private static readonly Regex FileRx = new Regex("^(\\d{4}-\\d\\d-\\d\\d)_([A-Za-z0-9]+)_([^.]*)");
        public static string RootOfFile(string name)
        {
            Match m = FileRx.Match(name ?? "");
            return m.Success ? m.Groups[2].Value.ToUpperInvariant() : null;
        }

        // ---------------------------------------------------------- 4. the raw guard (0.9.3, Directive 005 T1.7)
        // config.txt (read at the start, as every line):
        //   rawGuard = on | off      on by default; off: 0.9.2's deletes and words, no receipt, no ledger; /diag says so. Any other value
        //                            leaves it on.
        //   rawArchive = <full path> the folder that holds this PC's archive copies (a drive letter path or a share; never inside
        //                            the ticks folder: a file would be its own receipt). Not set: nothing that holds trades is
        //                            deleted. Its path is never shown on /diag or written to the ledger.
        //   rawHeldMaxMB = 2048      over this many MB of held files: an alert (nothing deleted). At least 64.
        //   rawMinFreeMB = 20480     under this many MB free on the ticks folder's drive: an alert (nothing deleted).
        private static bool guardOff;
        private static string archiveSet;   // the rawArchive line as written, or null
        public static long HeldMaxBytes = 2048L * 1048576, MinFreeBytes = 20480L * 1048576;
        public static bool GuardOn { get { return !guardOff; } }
        // The bytes free on the drive of a folder, or -1 when not known (the harness replaces it).
        public static Func<string, long> FreeBytesOf = DriveFree;
        private static long DriveFree(string folder)
        {
            try { return new DriveInfo(Path.GetPathRoot(Path.GetFullPath(folder))).AvailableFreeSpace; } catch (Exception) { return -1; }
        }
        private static void ResetGuardConfig() { guardOff = false; archiveSet = null; HeldMaxBytes = 2048L * 1048576; MinFreeBytes = 20480L * 1048576; ForgetArchive(); }
        private static void ForgetArchive() { lock (ArchiveSync) { archiveFor = null; archiveWhy = null; archiveAt = DateTime.MinValue; } }
        private static bool ReadGuardConfig(string key, string val)
        {
            string v = (val ?? "").Trim();
            if (key == "rawGuard")
            {
                string l = v.ToLowerInvariant();
                if (l == "off" || l == "false" || l == "0") guardOff = true;
                else if (l == "on" || l == "true" || l == "1") guardOff = false;
                return true;   // any other value leaves it as it is (on unless an earlier line turned it off)
            }
            if (key == "rawArchive") { v = v.Trim('"').Trim(); archiveSet = v.Length == 0 ? null : v; ForgetArchive(); return true; }
            long mb;
            if (key == "rawHeldMaxMB") { if (long.TryParse(v, NumberStyles.Integer, Inv, out mb) && mb >= 64) HeldMaxBytes = mb * 1048576; return true; }
            if (key == "rawMinFreeMB") { if (long.TryParse(v, NumberStyles.Integer, Inv, out mb) && mb >= 0) MinFreeBytes = mb * 1048576; return true; }
            return false;
        }

        // Why the rawArchive line cannot be used, or null: not a full path (a drive letter path or a share on Windows), or the ticks
        // folder itself or a folder inside it.
        public static string ArchiveProblem(string v)
        {
            try
            {
                if (v == null || v.Length == 0) return "it is empty";
                if (v.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || !Path.IsPathRooted(v)) return "it is not a full path";
                if (Path.DirectorySeparatorChar == '\\' && !(v.Length > 2 && char.IsLetter(v[0]) && v[1] == ':' && (v[2] == '\\' || v[2] == '/')) && !v.StartsWith("\\\\"))
                    return "it is not a drive letter path or a share";
                string a = Path.GetFullPath(v).TrimEnd('\\', '/'), t = Path.GetFullPath(Folder).TrimEnd('\\', '/');
                if (string.Equals(a, t, StringComparison.OrdinalIgnoreCase) || a.StartsWith(t + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) ||
                    a.StartsWith(t + "/", StringComparison.OrdinalIgnoreCase))
                    return "it is the ticks folder or inside it (a file would be its own receipt)";
                return null;
            }
            catch (Exception) { return "it is not a path"; }
        }

        private static volatile string archiveSeen = "not checked yet";   // the archive folder at the last check (never its path)
        // 0.9.3 (the review, S1): the archive's state is worked out at most once a minute (ArchiveCheckEveryMs), so an archive on an
        // offline share costs one wait a minute, not one a key; a change of the rawArchive line or rawGuard asks again at once.
        public static int ArchiveCheckEveryMs = 60000;
        private static string archiveFor, archiveWhy;
        private static DateTime archiveAt = DateTime.MinValue;
        private static long archiveProbes;
        private static readonly object ArchiveSync = new object();
        // The archive folder to read, or why there is none: "<word>: <words>".
        private static string ArchiveState(out string arch)
        {
            arch = null;
            string set = archiveSet;
            if (set == null) { archiveSeen = "not set"; return "no-archive: no archive folder is set (rawArchive in config.txt)"; }
            string bad = ArchiveProblem(set);
            if (bad != null) { archiveSeen = "not usable"; return "archive-unusable: the rawArchive line cannot be used: " + bad; }
            DateTime now = ChartBridgeBars.UtcNow();
            lock (ArchiveSync)
            {
                // the re-review, R1: only a refusal is kept for the minute; an archive found usable is looked at again at every
                // check (and again just before a delete, Guard), so a folder re-pointed meanwhile is never trusted from memory
                if (archiveFor == set && archiveWhy != null && archiveAt != DateTime.MinValue && (now - archiveAt).TotalMilliseconds < ArchiveCheckEveryMs && now >= archiveAt)
                    return archiveWhy;
                string why = ProbeArchive(set);
                archiveFor = set; archiveWhy = why; archiveAt = ChartBridgeBars.UtcNow();   // stamped after the probe (the re-review)
                if (why == null) arch = set;
                return why;
            }
        }
        // Once at the sender's start: check markers left by a run cut short (older than an hour) are deleted, in the ticks folder and
        // the archive's top, by their exact name form (tickguard.<32 hex>.probe) only.
        private static readonly Regex ProbeRx = new Regex("^tickguard\\.[0-9a-f]{32}\\.probe$");
        private static int CleanProbes()
        {
            int n = 0;
            List<string> folders = new List<string> { Folder };
            string set = archiveSet;
            if (!guardOff && set != null && ArchiveProblem(set) == null) folders.Add(set);
            DateTime now = ChartBridgeBars.UtcNow();
            foreach (string d in folders)
            {
                try
                {
                    if (!Directory.Exists(d)) continue;
                    foreach (string f in Directory.GetFiles(d, ProbePrefix + "*.probe"))
                        if (ProbeRx.IsMatch(Path.GetFileName(f)) && (now - File.GetLastWriteTimeUtc(f)).TotalMinutes > 60) { File.Delete(f); n++; }
                }
                catch (Exception) { }
            }
            return n;
        }
        // 0.9.3 (the review, B1): the archive is never the ticks folder under another name (a junction, a link, subst, a mapped
        // drive, a \\localhost share, an 8.3 short name), never inside it, and never holds it: a marker ChartBridge writes in the
        // ticks folder must not be seen in the archive (at its top or below), and a marker written in the archive must not be seen
        // in the ticks folder (at its top or below). Each marker's name is unique and no tick file's (FileRx never matches it); both
        // are deleted again at once. A marker that cannot be written, or a look that fails, makes the archive unusable (held).
        public const string ProbePrefix = "tickguard.";
        private static string ProbeArchive(string set)
        {
            Interlocked.Increment(ref archiveProbes);
            bool there;
            try { there = Directory.Exists(set); } catch (Exception) { there = false; }
            if (!there) { archiveSeen = "set, not reached"; return "archive-unreachable: the archive folder cannot be reached (a drive not there, or no access)"; }
            string inTicks = ProbePrefix + Guid.NewGuid().ToString("N") + ".probe", inArch = ProbePrefix + Guid.NewGuid().ToString("N") + ".probe";
            string a = Path.Combine(Folder, inTicks), b = Path.Combine(set, inArch);
            bool wroteA = false, wroteB = false;
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllText(a, "ChartBridge raw guard check; deleted at once"); wroteA = true;
                File.WriteAllText(b, "ChartBridge raw guard check; deleted at once"); wroteB = true;
                if (SeenUnder(set, inTicks) || SeenUnder(Folder, inArch))
                {
                    archiveSeen = "not usable";
                    return "archive-unusable: the rawArchive line cannot be used: it is the ticks folder under another name, inside it, or holds it (a file would be its own receipt)";
                }
                archiveSeen = "set and reached";
                return null;
            }
            catch (Exception)
            {
                archiveSeen = "not usable";
                return "archive-unusable: the rawArchive line cannot be used: ChartBridge could not write and look for its check marker there";
            }
            finally
            {
                if (wroteA) try { File.Delete(a); } catch (Exception) { }
                if (wroteB) try { File.Delete(b); } catch (Exception) { }
            }
        }
        // A file of this name in the folder or any folder below it (a look that fails throws: the caller holds).
        private static bool SeenUnder(string folder, string name)
        {
            if (File.Exists(Path.Combine(folder, name))) return true;
            return Directory.GetFiles(folder, name, SearchOption.AllDirectories).Length > 0;
        }

        // The files a receipt is asked for: those that hold trades with no other copy ChartBridge made itself (the raw and the day
        // files), and the state, the only record of which chunks were cut and sent (the sender's ledger).
        private static readonly string[] GuardedEnds = { ".raw", ".state", ".day.jsonl", ".day.jsonl.refused", ".day.jsonl.unstored" };
        public static bool Guarded(string file)
        {
            string n = Path.GetFileName(file ?? "");
            if (RootOfFile(n) == null) return false;
            foreach (string e in GuardedEnds) if (n.EndsWith(e, StringComparison.Ordinal)) return true;
            return false;
        }
        private static string KindOf(string file)
        {
            string n = Path.GetFileName(file ?? "");
            if (n.EndsWith(".raw", StringComparison.Ordinal)) return "raw";
            if (n.EndsWith(".state", StringComparison.Ordinal)) return "state";
            if (n.EndsWith(".refused", StringComparison.Ordinal)) return "refused day";
            if (n.EndsWith(".unstored", StringComparison.Ordinal)) return "unstored day";
            return "day";
        }

        private static string Sha256Hex(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 1 << 16))
            using (SHA256 h = SHA256.Create())
            {
                byte[] d = h.ComputeHash(fs);
                StringBuilder b = new StringBuilder(64);
                foreach (byte x in d) b.Append(x.ToString("x2", Inv));
                return b.ToString();
            }
        }
        private static bool Hex8(string s)
        {
            if (s.Length != 8) return false;
            foreach (char c in s) if (!((c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F'))) return false;
            return true;
        }

        // The last answer "no receipt" for each file, with what it was read from (the file's size and time, and each archive copy of
        // the same size, its name and time): the same signature again gives the same answer with nothing read (no sha256 again).
        // 0.9.3 (the review, N2): only a refusal is kept; a receipt is read again in full every time, so a release always hashes.
        private class Verdict { public string Sig, Why; }
        private static readonly object HeldSync = new object();
        private static readonly Dictionary<string, Verdict> Verdicts = new Dictionary<string, Verdict>(StringComparer.OrdinalIgnoreCase);
        private static long guardChecks, guardHashed, guardReleased, guardNoReceipt;
        // What a receipt was checked against: the file's size and time, and its archive copy's path, size and time.
        private class Checked { public long Len, T, RLen, RT; public string Receipt; }

        // null: the archive holds a receipt for the file (ok: what was checked); else "<word>: <words>".
        private const string NeedsHash = "needs-hash";   // NoReceipt's cheap answer: every cheap test passed; only a sha256 can tell
        private static string NoReceipt(string path, string arch, bool cheapOnly, out Checked ok)
        {
            ok = null;
            string kind = KindOf(path);
            try
            {
                FileInfo src = new FileInfo(path);
                long len = src.Length, t = src.LastWriteTimeUtc.Ticks;
                string name = Path.GetFileName(path);
                List<FileInfo> same = new List<FileInfo>();
                foreach (string c in Directory.GetFiles(arch, name + "*"))
                {
                    string cn = Path.GetFileName(c);
                    if (cn != name && !(cn.Length == name.Length + 9 && cn[name.Length] == '.' && Hex8(cn.Substring(name.Length + 1)))) continue;   // never .part, .sha256 or another name
                    if (string.Equals(Path.GetFullPath(c), Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)) continue;   // never the file itself (ProbeArchive covers its other names)
                    FileInfo ci = new FileInfo(c);
                    if (ci.Length == len) same.Add(ci);
                }
                string sig = len.ToString(Inv) + "|" + t.ToString(Inv) + "|" + string.Join("|", same.Select(c => Path.GetFileName(c.FullName) + ":" + c.LastWriteTimeUtc.Ticks.ToString(Inv)).OrderBy(x => x, StringComparer.Ordinal).ToArray());
                lock (HeldSync)
                {
                    Verdict v;
                    if (Verdicts.TryGetValue(path, out v) && v.Sig == sig) return v.Why;   // a refusal, nothing changed since
                }
                string why;
                if (same.Count == 0) why = "no-copy: the " + kind + " file has no copy of the same size in the archive folder";
                else if (cheapOnly) return NeedsHash;
                else
                {
                    string sha = Sha256Hex(path); Interlocked.Increment(ref guardHashed);
                    FileInfo after = new FileInfo(path);
                    if (!after.Exists || after.Length != len || after.LastWriteTimeUtc.Ticks != t) return "changed: the " + kind + " file changed while it was checked";
                    why = "copy-differs: the archive's copy of the " + kind + " file has the same size but another sha256";
                    foreach (FileInfo c in same)
                    {
                        string cn = Path.GetFileName(c.FullName);
                        if (cn != name && !cn.EndsWith("." + sha.Substring(0, 8), StringComparison.OrdinalIgnoreCase)) continue;   // a copy of another version
                        Interlocked.Increment(ref guardHashed);
                        if (Sha256Hex(c.FullName) == sha)
                        {
                            why = null;
                            ok = new Checked { Len = len, T = t, Receipt = c.FullName, RLen = c.Length, RT = c.LastWriteTimeUtc.Ticks };
                            break;
                        }
                    }
                }
                lock (HeldSync) { if (why != null) Verdicts[path] = new Verdict { Sig = sig, Why = why }; else Verdicts.Remove(path); }
                return why;
            }
            // a read that fails holds; so does a PC whose policy refuses SHA256 (FIPS enforced: SHA256.Create throws): it fails safe
            catch (Exception ex) { return "unreadable: the " + kind + " file or its archive copy could not be read (" + (ex is UnauthorizedAccessException ? "no access" : ex is IOException ? "in use, or not there" : "an error") + ")"; }
        }

        // The receipts of the files about to be deleted (the guarded ones that are there). null: each has one, or the guard is off;
        // else "<word>: <words>" for the first without. checkedAs: what each was checked against.
        private static string Guard(IEnumerable<string> files, Dictionary<string, Checked> checkedAs)
        {
            if (guardOff) return null;
            List<string> mine = files.Where(f => Guarded(f) && File.Exists(f)).ToList();
            if (mine.Count == 0) return null;   // nothing that holds trades is about to go
            string arch, bad = ArchiveState(out arch);
            if (bad != null) return bad;
            // the re-review, R2: every file's cheap answer first (a refusal remembered with the same signature, or no copy of the
            // same size); a sha256 is read only when every file has a candidate, so a held day costs a listing a look, not a hash
            foreach (string f in mine)
            {
                Checked ck0; string cheap = NoReceipt(f, arch, true, out ck0);
                if (cheap != NeedsHash) { Interlocked.Increment(ref guardChecks); return cheap; }
            }
            foreach (string f in mine)
            {
                Interlocked.Increment(ref guardChecks);
                Checked ck; string why = NoReceipt(f, arch, false, out ck);
                if (why != null) return why;
                checkedAs[f] = ck;
            }
            Action hh = GuardHashedForHarness; if (hh != null) hh();
            // the re-review, R1: the archive's identity looked at again right before a delete is allowed (the hashing took time)
            string again;
            lock (ArchiveSync)
            {
                again = ProbeArchive(arch);
                if (again != null) { archiveFor = arch; archiveWhy = again; archiveAt = ChartBridgeBars.UtcNow(); }
            }
            return again;
        }
        public static Action GuardHashedForHarness;   // the harness only: runs after the receipts are read, before the last identity look
        // Inside the lock, just before the delete: each guarded file still as it was checked, and its archive copy still there with
        // the size and time it was read with (null), or why not. 0.9.3 (the review, N3): this closes the window between the check
        // (outside the lock, so the writer never waits for a sha256) and the delete on both sides. What it cannot close: a hand
        // that rewrites the archive copy to the same size and time between this look and the delete (microseconds, by hand).
        private static string ChangedSinceChecked(IEnumerable<string> files, Dictionary<string, Checked> checkedAs)
        {
            if (guardOff) return null;
            foreach (string f in files)
            {
                if (!Guarded(f) || !File.Exists(f)) continue;
                Checked ck;
                if (!checkedAs.TryGetValue(f, out ck)) return "changed: the " + KindOf(f) + " file appeared after the check";
                FileInfo fi = new FileInfo(f), ri = new FileInfo(ck.Receipt);
                if (fi.Length != ck.Len || fi.LastWriteTimeUtc.Ticks != ck.T) return "changed: the " + KindOf(f) + " file changed while it was checked";
                if (!ri.Exists || ri.Length != ck.RLen || ri.LastWriteTimeUtc.Ticks != ck.RT) return "changed: the archive's copy of the " + KindOf(f) + " file changed while it was checked";
            }
            return null;
        }

        public static Action GuardStepForHarness;   // the harness only: runs between the receipts' check and the delete (a file changed there)
        public const string HeldMark = "held: ";
        private static bool IsHeld(string why) { return why != null && why.StartsWith(HeldMark, StringComparison.Ordinal); }
        private static string WordOf(string why) { int i = why.IndexOf(':'); return i > 0 ? why.Substring(0, i) : why; }
        private static string TextOf(string why) { int i = why.IndexOf(": ", StringComparison.Ordinal); return i > 0 ? why.Substring(i + 2) : why; }
        private static string DeletedWords() { return guardOff ? "" : " (each file that holds trades had its archive copy checked: the same size and sha256)"; }   // off: 0.9.2's words (the review, N5)
        private static bool IsHeldBase(string b) { if (guardOff) return false; lock (HeldSync) return HeldBases.ContainsKey(b); }

        // The sessions and contracts held, by file base.
        private class HeldDay { public string Key, Kind, Due, Why, Word, Since; }
        private static readonly Dictionary<string, HeldDay> HeldBases = new Dictionary<string, HeldDay>(StringComparer.Ordinal);
        private static long heldBytes;
        private static volatile string guardAlert;

        // A delete held: said once for each reason (the Output window and one ledger line), kept in /diag.
        private static void NoteHeld(string b, string key, string kind, string due, string held, string dueWord, long rawBytes)
        {
            string text = TextOf(held), word = WordOf(held);
            bool say;
            lock (HeldSync)
            {
                HeldDay h;
                say = !HeldBases.TryGetValue(b, out h) || h.Word != word;   // the review, N7: said on a change of reason, once a run
                if (h == null) h = new HeldDay { Since = EtToday() };
                h.Key = key; h.Kind = kind; h.Due = due; h.Why = text; h.Word = word;
                HeldBases[b] = h;
            }
            if (!say) return;
            Ledger(key, "held", dueWord, word, "rawBytes=" + rawBytes.ToString(Inv));
            ChartBridgeServer.Log("the tick file for " + key + ": kept, not deleted (" + due + "): " + text + ". It is deleted only once the archive holds a copy of each file of the same size and sha256 (rawArchive in config.txt); tried again at each look at the folder");
            RecountDisk();
        }
        // A delete done (packed or pruned): the ledger line, and the hold released.
        private static void NoteDeleted(string b, string key, string evt, string word, long rawBytes, bool hadGuarded)
        {
            bool was;
            lock (HeldSync) { was = HeldBases.Remove(b); Verdicts.Remove(Path.Combine(Folder, b + ".raw")); Verdicts.Remove(Path.Combine(Folder, b + ".state")); }
            if (was) Interlocked.Increment(ref guardReleased);
            if (guardOff) Interlocked.Increment(ref guardNoReceipt);
            if (!hadGuarded) return;   // the review, N4: nothing that holds trades went (a .day.last or .day.asked alone): no ledger line
            List<string> f = new List<string>();
            if (word != null) f.Add(word);
            f.Add("rawBytes=" + rawBytes.ToString(Inv)); f.Add("receipt=" + (guardOff ? "none" : "checked"));
            Ledger(key, evt, f.ToArray());
        }

        // ticks/tickledger.txt (the capture-quality design's ledger, section 4.1): append only, one line an event, tab separated:
        // <key> TAB <event> TAB <words and counts> TAB at=<UTC>. Reason words come from a fixed list, never free text, never a price
        // or a path: held <packed|old|refused> <no-archive|archive-unusable|archive-unreachable|no-copy|copy-differs|changed|unreadable>
        // rawBytes=<n>; raw-deleted rawBytes=<n> receipt=<checked|none>; pruned <old|refused> rawBytes=<n> receipt=<checked|none>;
        // held-gone (the files left the folder by another hand); alert <held-over-cap|disk-low> heldMB=<n> freeMB=<n>; alert-over.
        // Never deleted or cut by ChartBridge; at LedgerMaxBytes it stops growing and /diag says so.
        public const string LedgerName = "tickledger.txt";
        public static long LedgerMaxBytes = 16L * 1048576;
        private static readonly object LedgerSync = new object();
        private static volatile bool ledgerFull;
        private static long ledgerErrors;
        private static void Ledger(string key, string evt, params string[] fields)
        {
            if (guardOff) return;   // the review, N5: rawGuard = off writes no ledger (0.9.2 had none)
            try
            {
                lock (LedgerSync)
                {
                    Directory.CreateDirectory(Folder);
                    string path = Path.Combine(Folder, LedgerName);
                    FileInfo fi = new FileInfo(path);
                    if (fi.Exists && fi.Length >= LedgerMaxBytes) { ledgerFull = true; return; }
                    ledgerFull = false;
                    string at = DateTime.SpecifyKind(ChartBridgeBars.UtcNow(), DateTimeKind.Utc).ToString("yyyy-MM-ddTHH:mm:ssZ", Inv);
                    List<string> parts = new List<string> { key, evt };
                    parts.AddRange(fields);
                    parts.Add("at=" + at);
                    File.AppendAllText(path, string.Join("\t", parts.Select(x => (x ?? "").Replace('\t', ' ').Replace('\n', ' ').Replace('\r', ' ')).ToArray()) + "\n");
                }
            }
            catch (Exception) { Interlocked.Increment(ref ledgerErrors); }
        }

        // The key of a file base ("2026-10-06_ES_12-26" is "2026-10-06 ES 12-26").
        private static string KeyOfBase(string b) { return b != null && b.Length > 11 ? b.Substring(0, 10) + " " + b.Substring(11).Replace('_', ' ') : b; }
        private static long SizeOf(string path) { try { FileInfo f = new FileInfo(path); return f.Exists ? f.Length : 0; } catch (Exception) { return 0; } }
        private static string BaseOfName(string name) { return RootOfFile(name) == null ? null : name.Substring(0, name.IndexOf('.') < 0 ? name.Length : name.IndexOf('.')); }

        // After each count of the folder: the held bases whose files are gone are forgotten, and the alerts (held over the cap, the
        // drive low) said when they change. Nothing is ever deleted here.
        private static void GuardAfterCount(HashSet<string> hb, HashSet<string> seen, bool listed)
        {
            if (listed)
            {
                List<KeyValuePair<string, HeldDay>> gone;
                // the review, S2: only a base held when the folder was read (hb) can be gone; one held while it was read is looked at next time
                lock (HeldSync) { gone = HeldBases.Where(kv => hb.Contains(kv.Key) && !seen.Contains(kv.Key)).ToList(); foreach (var kv in gone) HeldBases.Remove(kv.Key); }
                foreach (var kv in gone)
                {
                    Ledger(kv.Value.Key, "held-gone");
                    ChartBridgeServer.Log("the tick file for " + kv.Value.Key + ": its held files are no longer in the ticks folder (ChartBridge did not delete them)");
                }
            }
            if (guardOff) { guardAlert = null; return; }
            long held = Interlocked.Read(ref heldBytes), free = FreeBytesOf(Folder);
            string a = null, word = null;
            if (held > HeldMaxBytes) { word = "held-over-cap"; a = "the files held for want of an archive copy are " + (held / 1048576) + " MB, over rawHeldMaxMB (" + (HeldMaxBytes / 1048576) + " MB): nothing is deleted; the archive needs a look (/diag tickFile.rawGuard)"; }
            else if (free >= 0 && free < MinFreeBytes) { word = "disk-low"; a = "the ticks folder's drive has " + (free / 1048576) + " MB free, under rawMinFreeMB (" + (MinFreeBytes / 1048576) + " MB)" + (held > 0 ? ", with " + (held / 1048576) + " MB of files held for want of an archive copy" : "") + ": nothing is deleted for it"; }
            string was = guardAlert;
            if (a == was) return;
            guardAlert = a;
            if (a != null)
            {
                Ledger("folder", "alert", word, "heldMB=" + (held / 1048576), "freeMB=" + (free < 0 ? "unknown" : (free / 1048576).ToString(Inv)));
                ChartBridgeServer.Log("ERROR: the tick file: " + a);
            }
            else if (was != null)
            {
                Ledger("folder", "alert-over");
                ChartBridgeServer.Log("the tick file: the raw guard's alert is over");
            }
        }

        private static string GuardDiagJson()
        {
            StringBuilder b = new StringBuilder();
            long held = Interlocked.Read(ref heldBytes), free = FreeBytesOf(Folder);
            string archive = guardOff ? "not asked (rawGuard = off)" : archiveSet == null ? "not set" : ArchiveProblem(archiveSet) != null ? "not usable: " + ArchiveProblem(archiveSet) : archiveSeen;
            string note = guardOff ? "rawGuard = off: the raw, state and day files are deleted without an archive receipt (0.9.2's behaviour)"
                        : archiveSet == null ? "rawArchive is not set: no raw, state or day file is deleted until it names the archive folder"
                        : null;
            List<KeyValuePair<string, HeldDay>> list; lock (HeldSync) list = HeldBases.OrderBy(kv => kv.Key, StringComparer.Ordinal).ToList();
            b.Append("{\"on\":").Append(guardOff ? "false" : "true")
             .Append(",\"archive\":").Append(CbJson.Str(archive))
             .Append(",\"held\":").Append(list.Count)
             .Append(",\"heldMB\":").Append(CbJson.Num(Math.Round(held / 1048576.0, 1))).Append(",\"heldMaxMB\":").Append(HeldMaxBytes / 1048576)
             .Append(",\"freeMB\":").Append(free < 0 ? "null" : (free / 1048576).ToString(Inv)).Append(",\"minFreeMB\":").Append(MinFreeBytes / 1048576)
             .Append(",\"probes\":").Append(Interlocked.Read(ref archiveProbes)).Append(",\"checks\":").Append(Interlocked.Read(ref guardChecks)).Append(",\"hashed\":").Append(Interlocked.Read(ref guardHashed))
             .Append(",\"released\":").Append(Interlocked.Read(ref guardReleased)).Append(",\"withoutReceipt\":").Append(Interlocked.Read(ref guardNoReceipt))
             .Append(",\"ledgerFull\":").Append(ledgerFull ? "true" : "false").Append(",\"ledgerErrors\":").Append(Interlocked.Read(ref ledgerErrors))
             .Append(",\"alert\":").Append(guardAlert == null ? "null" : CbJson.Str(guardAlert))
             .Append(",\"note\":").Append(note == null ? "null" : CbJson.Str(note))
             .Append(",\"heldFiles\":{")
             .Append(string.Join(",", list.Select(kv => CbJson.Str(kv.Value.Key) + ":{\"kind\":" + CbJson.Str(kv.Value.Kind) + ",\"due\":" + CbJson.Str(kv.Value.Due) +
                 ",\"why\":" + CbJson.Str(kv.Value.Why) + ",\"word\":" + CbJson.Str(kv.Value.Word) + ",\"since\":" + CbJson.Str(kv.Value.Since) + "}").ToArray()))
             .Append("}}");
            return b.ToString();
        }
        private static void ResetGuardRun()
        {
            lock (HeldSync) { HeldBases.Clear(); Verdicts.Clear(); }
            Interlocked.Exchange(ref heldBytes, 0); Interlocked.Exchange(ref guardChecks, 0); Interlocked.Exchange(ref guardHashed, 0);
            Interlocked.Exchange(ref guardReleased, 0); Interlocked.Exchange(ref guardNoReceipt, 0); Interlocked.Exchange(ref ledgerErrors, 0);
            guardAlert = null; archiveSeen = "not checked yet"; ledgerFull = false; ForgetArchive(); Interlocked.Exchange(ref archiveProbes, 0);
        }

        // ---------------------------------------------------------- the threads
        private static readonly object Gate = new object();
        private static ManualResetEvent stopEvent;
        private static Thread writer, sender;
        private static int generation;

        public static void Start()
        {
            Stop();
            lock (Gate)
            lock (CutSync)   // waits for a cut of the old sender still in progress (CutOnce)
            {
                Interlocked.Exchange(ref droppedQueue, 0); Interlocked.Exchange(ref droppedDisk, 0); Interlocked.Exchange(ref outside, 0);
                Interlocked.Exchange(ref written, 0); Interlocked.Exchange(ref feedDrops, 0); Interlocked.Exchange(ref lostTotal, 0);
                lostTaken = 0; Interlocked.Exchange(ref firstLostU, 0); Interlocked.Exchange(ref lastLostU, 0);
                Interlocked.Exchange(ref droppedQueueOther, 0); Interlocked.Exchange(ref droppedDiskOther, 0); Interlocked.Exchange(ref lostTotalOther, 0); Interlocked.Exchange(ref pruned, 0);
                lostTakenOther = 0; Interlocked.Exchange(ref firstLostUOther, 0); Interlocked.Exchange(ref lastLostUOther, 0);
                long ignored; while (DropTimes.TryDequeue(out ignored)) { }
                runStartUtc = ChartBridgeBars.UtcNow();
                error = ""; lastDay = ""; deskHasNone = false; retryAt = DateTime.MinValue;
                ResetGuardRun();   // 0.9.3: the raw guard's holds and counts are this run's (a held file is held again at the first look)
                lock (Sync) { PrunedSaid.Clear(); WrittenByRoot.Clear(); Keys.Clear(); Recheck.Clear(); AsideFailed.Clear(); LastSent.Clear(); RetryAtDay.Clear(); TriesDay.Clear(); SessionDrops.Clear(); DayAgainAt.Clear(); DayAgainTries.Clear(); AskedDay.Clear(); RawGoneSaid.Clear(); ScanDeleteSaid.Clear(); packAgainAt = DateTime.MinValue; }
                if (!On) { dayState = "off"; return; }
                // 0.9.3 (the review, S4): never a surprise: on with no archive, every delete of a file that holds trades is held
                if (!guardOff && archiveSet == null)
                    ChartBridgeServer.Log("the tick file: rawGuard is on and rawArchive is not set: holding every delete (no archive set); a PC with no archive yet sets rawGuard = off in config.txt until it has one");
                dayState = "starting";
                ManualResetEvent stop = new ManualResetEvent(false);
                stopEvent = stop;
                int gen = ++generation;
                capturing = true;
                writer = new Thread(() => WriterLoop(gen, stop)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "ChartBridge tick file" };
                sender = new Thread(() => SenderLoop(gen, stop)) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "ChartBridge tick chunks" };
                writer.Start(); sender.Start();
            }
        }

        public static void Stop()
        {
            Thread w, s;
            lock (Gate)
            {
                capturing = false;
                generation++;
                try { if (stopEvent != null) stopEvent.Set(); } catch (Exception) { }
                stopEvent = null;
                w = writer; s = sender; writer = null; sender = null;
            }
            lock (AbortSync) { stopGen++; try { if (inFlight != null) inFlight.Abort(); } catch (Exception) { } }
            foreach (Thread t in new Thread[] { w, s })
                try { if (t != null && t != Thread.CurrentThread) t.Join(250); } catch (Exception) { }
        }

        private static bool Stopping(int gen, ManualResetEvent stop) { return gen != Volatile.Read(ref generation) || stop.WaitOne(0); }

        private static void WriterLoop(int gen, ManualResetEvent stop)
        {
            try { Directory.CreateDirectory(Folder); RecountDisk(); } catch (Exception ex) { error = "the ticks folder: " + ex.Message; }
            while (true)
            {
                bool last = stop.WaitOne(WriteEveryMs) || gen != Volatile.Read(ref generation);
                try { WriteOnce(); } catch (Exception ex) { error = "tick file write error: " + ex.Message; CbLogLimit.Error("tick file write error", ex); }
                if (last) return;   // the stop: what was queued is written once more, then nothing
            }
        }

        private static void SenderLoop(int gen, ManualResetEvent stop)
        {
            Func<bool> stopping = () => Stopping(gen, stop);
            try { CleanProbes(); } catch (Exception) { }   // 0.9.3: check markers of a run cut short
            try { LoadDays(); ScanFolder(); } catch (Exception ex) { error = "the ticks folder could not be read: " + ex.Message; }
            System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
            long lastCut = 0;
            while (!stop.WaitOne(SendEveryMs))
            {
                if (stopping()) return;
                try
                {
                    if (since.ElapsedMilliseconds - lastCut >= ChunkEveryMs) { lastCut = since.ElapsedMilliseconds; ScanFolder(); PruneOthers(); CutOnce(gen); }
                    SendChunks(stopping);
                    SendDays(stopping);
                    AskPacked(stopping);
                }
                catch (Exception ex) { error = "tick file send error: " + ex.Message; CbLogLimit.Error("tick file send error", ex); }
            }
        }

        // ---------------------------------------------------------- /diag "tickFile"
        public static string DiagJson()
        {
            StringBuilder b = new StringBuilder();
            DateTime now = ChartBridgeBars.UtcNow().Date;
            b.Append("{\"on\":").Append(On ? "true" : "false")
             .Append(",\"capturing\":").Append(capturing ? "true" : "false")
             .Append(",\"queue\":").Append(Volatile.Read(ref queued) + Volatile.Read(ref queuedOther)).Append(",\"queueMax\":").Append(QueueMax)
             .Append(",\"droppedQueue\":").Append(Interlocked.Read(ref droppedQueue)).Append(",\"droppedDisk\":").Append(Interlocked.Read(ref droppedDisk))
             .Append(",\"outside\":").Append(Interlocked.Read(ref outside)).Append(",\"written\":").Append(Interlocked.Read(ref written))
             .Append(",\"feedDrops\":").Append(Interlocked.Read(ref feedDrops))
             .Append(",\"diskMB\":").Append(CbJson.Num(Math.Round(Interlocked.Read(ref diskBytes) / 1048576.0, 1))).Append(",\"maxMB\":").Append(MaxBytes / 1048576)
             .Append(",\"roots\":[").Append(string.Join(",", roots.Select(r => CbJson.Str(r)).ToArray())).Append(']')
             .Append(",\"morning\":").Append(Morning ? "true" : "false")
             .Append(",\"quotes\":").Append(Quotes ? "true" : "false")
             // review D7: the other roots' own queue, budget and drops (also in queue, droppedQueue and droppedDisk), files pruned this run
             .Append(",\"queueOther\":").Append(Volatile.Read(ref queuedOther)).Append(",\"queueOtherMax\":").Append(OtherQueueMax)
             .Append(",\"droppedQueueOther\":").Append(Interlocked.Read(ref droppedQueueOther)).Append(",\"droppedDiskOther\":").Append(Interlocked.Read(ref droppedDiskOther))
             .Append(",\"otherMB\":").Append(CbJson.Num(Math.Round(Interlocked.Read(ref otherBytes) / 1048576.0, 1))).Append(",\"otherMaxMB\":").Append(OtherBudget / 1048576)
             .Append(",\"otherKeepDays\":").Append(OtherKeepDays).Append(",\"pruned\":").Append(Interlocked.Read(ref pruned))
             .Append(",\"rawGuard\":").Append(GuardDiagJson());   // 0.9.3: the raw guard (counts and words; never the archive's path)
            List<KeyFiles> keys; lock (Sync) keys = Keys.Values.OrderBy(k => k.Key, StringComparer.Ordinal).ToList();
            // 0.8.0: the counts per root: every root of tickFileRoots, and any other root a file or a day of this folder is of (one
            // left from before the list changed). written: trades written this run; files: raw files known; bytes: their size;
            // chunks, sent: cut and taken by The Desk; days: final days recorded in tickdays.txt, packed: of them packed.
            SortedDictionary<string, long[]> per = new SortedDictionary<string, long[]>(StringComparer.Ordinal);
            Func<string, long[]> row = r => { long[] a; if (!per.TryGetValue(r, out a)) { a = new long[7]; per[r] = a; } return a; };
            foreach (string r in roots) row(r);
            foreach (KeyFiles k in keys)
            {
                long[] a = row(RootOfContract(k.Contract));
                long size = 0; try { if (File.Exists(k.Raw)) { size = new FileInfo(k.Raw).Length; a[1]++; } } catch (Exception) { }
                a[2] += size;
                lock (Sync) { a[3] += k.Cuts.Count; a[4] += k.Sent.Count; }
            }
            lock (Sync)
            {
                foreach (KeyValuePair<string, long> kv in WrittenByRoot) row(kv.Key)[0] += kv.Value;
                foreach (DayRec d in Days.Values) { long[] a = row(RootOfContract(ContractOfKey(d.Key))); a[5]++; if (d.Packed) a[6]++; }
            }
            b.Append(",\"byRoot\":{").Append(string.Join(",", per.Select(kv => CbJson.Str(kv.Key) + ":{\"written\":" + kv.Value[0] + ",\"files\":" + kv.Value[1] +
                ",\"bytes\":" + kv.Value[2] + ",\"chunks\":" + kv.Value[3] + ",\"sent\":" + kv.Value[4] + ",\"days\":" + kv.Value[5] + ",\"packed\":" + kv.Value[6] + "}").ToArray())).Append('}');
            b.Append(",\"files\":{");
            List<string> old = new List<string>();
            bool first = true;
            foreach (KeyFiles k in keys)
            {
                long size = 0; try { if (File.Exists(k.Raw)) size = new FileInfo(k.Raw).Length; } catch (Exception) { }
                DateTime s; int age = DateTime.TryParseExact(k.Session, "yyyy-MM-dd", Inv, DateTimeStyles.None, out s) ? (int)(now - s.Date).TotalDays : 0;
                if (age > RawOldDays && File.Exists(k.Raw)) old.Add(k.Key);
                int cuts, sent, aside; lock (Sync) { cuts = k.Cuts.Count; sent = k.Sent.Count; aside = k.Aside.Count; }
                if (!first) b.Append(','); first = false;
                b.Append(CbJson.Str(k.Key)).Append(":{\"bytes\":").Append(size).Append(",\"chunks\":").Append(cuts).Append(",\"sent\":").Append(sent)
                 .Append(",\"aside\":").Append(aside).Append(",\"ageDays\":").Append(age).Append('}');
            }
            b.Append("},\"lastSent\":{");
            lock (Sync) b.Append(string.Join(",", LastSent.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => CbJson.Str(kv.Key) + ":" + CbJson.Str(kv.Value)).ToArray()));
            b.Append("},\"days\":{");
            lock (Sync) b.Append(string.Join(",", Days.Values.OrderBy(d => d.Key, StringComparer.Ordinal).Select(d => CbJson.Str(d.Key) + ":{\"check\":" + CbJson.Str(d.Check) + ",\"stored\":" + (d.Stored ? "true" : "false") + ",\"packed\":" + (d.Packed ? "true" : "false") + ",\"rule\":" + d.Rule.ToString(Inv) + "}").ToArray()));
            b.Append("},\"recheck\":[");
            lock (Sync) b.Append(string.Join(",", Recheck.OrderBy(x => x, StringComparer.Ordinal).Select(x => CbJson.Str(x)).ToArray()));
            b.Append("],\"packWait\":{");
            List<DayRec> pw; lock (Sync) pw = Days.Values.Where(d => d.Stored && !d.Packed && TickCheck.IsPassed(d.Check)).OrderBy(d => d.Key, StringComparer.Ordinal).ToList();
            b.Append(string.Join(",", pw.Select(d =>
            {
                string asked = ""; try { if (File.Exists(AskedFile(d.Key))) asked = File.ReadAllText(AskedFile(d.Key)).Trim(); } catch (Exception) { }
                return CbJson.Str(d.Key) + ":{\"lastPart\":" + (File.Exists(LastPartFile(d.Key)) ? "true" : "false") + ",\"asked\":" + (asked.Length > 0 ? CbJson.Str(asked) : "null") + "}";
            }).ToArray()));
            b.Append("},\"rawOld\":[").Append(string.Join(",", old.Select(x => CbJson.Str(x)).ToArray())).Append(']')
             .Append(",\"rawOldNote\":").Append(old.Count > 0 ? CbJson.Str(old.Count + " raw file(s) older than " + RawOldDays + " days: a raw file is deleted only after its day is packed and stored at The Desk" + (guardOff ? "" : " and the archive holds a checked copy (rawGuard)")) : "null")
             .Append(",\"dayState\":").Append(CbJson.Str(dayState ?? ""))
             .Append(",\"lastDay\":").Append(CbJson.Str(lastDay ?? ""))
             .Append(",\"deskHasNoTicks\":").Append(deskHasNone ? "true" : "false")
             .Append(",\"lastError\":").Append(CbJson.Str(error ?? "")).Append('}');
            return b.ToString();
        }
    }
}
