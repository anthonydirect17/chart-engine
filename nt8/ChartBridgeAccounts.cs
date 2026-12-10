// ChartBridge accounts (protocol v3, ChartBridge 0.4.0). Part of the ChartBridge add-on; install it with the other files.
// See nt8/PROTOCOL.md, "Protocol v3 (ChartBridge 0.4.0)" and its "Accounts" section.
//
// This file never places, changes or cancels an order (no Submit, Change, Cancel or Flatten here). It holds:
//   (the v3 switches, which pages speak v3, and v3's strict messages are in ChartBridgeV3.cs, shared by every v3 lane);
//   - gate 2 with accountChecks on (the default since Anthony's 2026-10-07 decision): the page's per-account checkmark, which ChartBridge saves itself in accounts.txt
//     next to config.txt. First start (no accounts.txt) pre-checks tradeAccounts; afterwards only the checkmarks count.
//     trading = true stays the master switch above every checkmark (ChartBridgeOrders.AccountTradable checks it first);
//   - Gone: an account that is disconnected (after it was connected) or disabled for 10 s without a break is listed Gone and
//     the pages are told; entries wait until it is back. ChartBridge never clears a checkmark (Anthony, 2026-10-07: "I will
//     manage the checkmarks"; 0.4.2): Gone keeps it, and NinjaTrader's trailing drawdown never makes an account Gone (it is
//     shown in the Room column only). History is kept (nothing is deleted); every change is one Output line and one
//     accounts.log line;
//   - 0.5.1, connected accounts only: an account is watched and listed once it has been seen Connected in this NinjaTrader
//     session (since NinjaTrader's process started, so an F5 keeps it); one that never connected this session is never
//     watched, listed or written. A new one starts unchecked. Once seen, a drop leaves it listed Gone as before. Hide
//     (accountArchive with the page's confirm) for any flat account that is not the bot's, a copier leader or follower, or
//     an agent's; it stays archived until Show (accountUnarchive), which brings it back unchecked. An archived account that
//     NinjaTrader shows with a position or working orders is listed again at once (unchecked), so archiving never strands
//     an exit. Plain off records not seen Connected for 30 days are forgotten (trade and archived never are). An account that becomes listed reaches signed-in pages at once (its
//     orders and positions), and is watched from the 1 s check that first sees it Connected. The last time each account was seen Connected is in
//     accounts-detail.txt, a file of its own: accounts.txt keeps the exact 0.5.0 format, because 0.5.0's reader (and
//     0.4.x's) refuses the whole file for any line that is not <state> <time> <name>, a 4th field or a comment included;
//   - the "accounts" message: every watched account with its connection, checkmark, money, positions and the room to its
//     trailing drawdown and daily loss limit where NinjaTrader reports them (else null with a plain reason, never estimated);
//   - the exit side of gate 2 (flatten, cancel, moving a stop or target, cancel from the Working orders tab): a watched,
//     Connected account that is not Backtest or Playback and not archived; closing always works.
// With accountChecks off, gate 2 is tradeAccounts exactly as in 0.3.8: ChartBridgeOrders.cs asks this file nothing for
// v2 pages, no file is read or written, and no account goes Gone.
//
// What NinjaTrader 8 reports (checked against NinjaTrader's help guide, 2026-10-07):
//   - Account.Get(AccountItem, Currency) is documented; the documented AccountItem values include CashValue,
//     RealizedProfitLoss and UnrealizedProfitLoss (used for balance, realizedToday and unrealized).
//   - TrailingMaxDrawdown is NOT in the documented AccountItem list, but the Accounts tab's "Trailing max drawdown" column
//     is documented as "the remaining value of the trailing max drawdown", and NinjaTrader staff read it with
//     account.Get(AccountItem.TrailingMaxDrawdown, ...) "if your broker provides the information". It is read here by name
//     (so a NinjaTrader without it still compiles) as dollars left. Get answers 0 when nothing is reported, so a 0 is
//     taken as "not reported" until NinjaTrader has given a non-zero value for that account this run.
//   - The daily loss limit is documented only as a column showing "the percentage of the daily loss limit that has been
//     reached", not dollars left, so roomDailyLoss is always null with that reason (never converted or estimated).
//   - Disabled: Account.AccountStatusUpdate (documented, static) gives e.Account and e.Status; the Status values are not
//     documented. An account whose last status text is "Disabled" counts as disabled. Attached by reflection.
//   - sim: the account's Provider (read by reflection) is "Simulator". Unknown means false (not a Sim account), the safe side.
// Written in C# 5 syntax (NinjaTrader 8 compiles NinjaScript as C# 5).
#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    // ------------------------------------------------------------------ accounts, the checkmark and Gone
    public static class ChartBridgeAccounts
    {
        public const double GraceMs = 10000;   // "Gone ... for 10 s without a break (the grace)"
        public const int TickMs = 1000;        // the check and the money in "accounts": at most once a second
        public const string Header = "# ChartBridge accounts (written by ChartBridge; do not edit)";
        public const string ReadFailedText = "accounts.txt could not be read: trading is off for every account until it can";
        public const double PruneMs = 30.0 * 24 * 3600 * 1000;   // 0.5.1: a plain off record not seen Connected for 30 days is forgotten
        public const double PruneEveryMs = 3600000;               // checked once an hour (and at the first check)
        public const double SeenWriteMs = 3600000;                // the last-connected time is saved at most once an hour per account
        public const string DetailHeader = "# ChartBridge account details (written by ChartBridge; do not edit)";

        public static bool On { get { return ChartBridgeV3.AccountChecks; } }
        public static bool CancelFromListOn { get { return ChartBridgeV3.CancelFromList; } }

        private static string FilePath { get { return Path.Combine(ChartBridgeConfig.Folder, "accounts.txt"); } }
        private static string LogPath { get { return Path.Combine(ChartBridgeConfig.Folder, "accounts.log"); } }
        private static string DetailPath { get { return Path.Combine(ChartBridgeConfig.Folder, "accounts-detail.txt"); } }

        // ---------------------------------------------------------- memory (Mem: never held during file I/O or a NinjaTrader call)
        private static readonly object Mem = new object();
        private static readonly object FileLock = new object();   // one write of accounts.txt or accounts.log at a time

        private class Rec { public string Name; public string State; public long ChangedMs; }   // State: trade, off or archived
        private class Live
        {
            public double BadSince = -1; public bool Gone; public string GoneWhy; public long GoneSince;
            public bool Busy;   // 0.5.1: last seen with a position or working orders (for Hide while NinjaTrader does not list it)
        }

        private static readonly Dictionary<string, Rec> Recs = new Dictionary<string, Rec>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, Live> Lives = new Dictionary<string, Live>(StringComparer.OrdinalIgnoreCase);
        // 0.5.1 (accounts-detail.txt): when each account was last seen Connected (UTC ms).
        private static readonly Dictionary<string, double> ConnectedAt = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        private static readonly Dictionary<string, string> ConnectedSession = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // the NinjaTrader session that saw it
        private static bool detailDirty;     // memory differs from accounts-detail.txt
        private static bool detailSaveFailed;   // the last save of accounts-detail.txt failed (said once)
        private static bool detailReadError; // accounts-detail.txt exists but could not be read: never rewritten this run
        private static double lastPruneMs = -1;
        // 0.5.1: this NinjaTrader session: its process id and start (SessionId) and the start in UTC ms (SessionStartMs, used when
        // the id cannot be read or a saved time has none). An account saved as seen Connected by this session counts as seen after
        // an F5. Public for the harness, which sets them to stand for a new session.
        public static double SessionStartMs;
        public static string SessionId;
        private static readonly object ListedLock = new object();
        private static readonly HashSet<string> ListedBefore = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // listed at the last look (TellNewlyListed)
        private static readonly Dictionary<string, string> StatusText = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // AccountStatusUpdate
        private static readonly HashSet<string> DrawdownSeen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);   // a non-zero trailing drawdown seen this run
        private static readonly HashSet<string> EverConnected = new HashSet<string>(StringComparer.OrdinalIgnoreCase);  // seen Connected this run (lead's default: only these can go Gone by disconnecting)
        private static readonly List<string[]> PendingLog = new List<string[]>();   // accounts.log lines not written yet (Mem)
        private static bool loaded;          // accounts.txt read, or made on a first start, this run
        private static string readError;     // accounts.txt exists but could not be read: every checkmark off, never rewritten this run
        private static string startAlarm;    // said to each page as it signs in (a status error)
        private static bool dirty;           // memory differs from accounts.txt
        private static string saveError;     // the last save failed (an alarm was raised once)
        private static string lastAccountsJson;

        private static Timer timer;
        private static int ticking;

        private static bool IsV3(ChartBridgeClient c) { return ChartBridgeV3.IsV3(c); }

        // ---------------------------------------------------------- start and stop
        // ChartBridgeServer.Start, before the accounts are watched (their watch list reads the checkmarks). Reads accounts.txt
        // here; every write happens later on the timer's thread or a page's thread, never NinjaTrader's.
        public static void Start()
        {
            ChartBridgeBranches.LoadPersonal();   // 0.6.16: the personal account's pick, before the agents start
            StartNow(ChartBridgeTime.NowUtcMs());
            WatchStatus();
            timer = new Timer(delegate { try { Tick(ChartBridgeTime.NowUtcMs()); } catch (Exception ex) { ChartBridgeServer.Log("accounts check error: " + ex.Message); } }, null, TickMs, TickMs);
        }

        public static void Stop()
        {
            try { if (timer != null) timer.Dispose(); } catch (Exception) { }
            timer = null;
            UnwatchStatus();
            FinalSave();   // 0.5.1: what is in memory (a first connected time, a log line) is not lost at a stop
            ChartBridgeGroups.Stop();   // 0.5.8: the account marks (highs, day start) as they are
            Clear();
        }

        public const int StopSaveWaitMs = 200;

        // 0.5.1: the last save at a stop, on the thread that stops ChartBridge (NinjaTrader's at an F5), so it waits at most
        // StopSaveWaitMs for a save already under way; if that one does not finish in time this save is skipped with an Output
        // line (the next start reads both files again; at most the last second's connected times and log lines are lost).
        private static void FinalSave()
        {
            bool got = false;
            try
            {
                got = Monitor.TryEnter(FileLock, StopSaveWaitMs);
                if (!got) { ChartBridgeServer.Log("accounts: a save was under way at the stop; the last save is skipped (the next start reads the files again)"); return; }
                Save();
                FlushLog();
            }
            catch (Exception ex) { ChartBridgeServer.Log("accounts: the last save at the stop failed (" + ex.Message + ")"); }
            finally { if (got) Monitor.Exit(FileLock); }
        }

        public static void Clear()
        {
            lock (Mem)
            {
                Recs.Clear(); Lives.Clear(); ConnectedAt.Clear(); ConnectedSession.Clear(); StatusText.Clear(); DrawdownSeen.Clear(); EverConnected.Clear(); PendingLog.Clear();
                loaded = false; readError = null; startAlarm = null; dirty = false; detailDirty = false; detailSaveFailed = false; detailReadError = false; saveError = null; lastAccountsJson = null;
                lastPruneMs = -1;
            }
            lock (ListedLock) ListedBefore.Clear();
            ChartBridgeGroups.Clear();   // 0.5.8: read again at the next start (or at first use)
        }

        // Reads accounts.txt (accountChecks on only). Public for the harness, which runs it on its own thread.
        public static void StartNow(double now)
        {
            Clear();
            SessionStartMs = SessionStart(now);
            SessionId = ProcessSession();
            ChartBridgeGroups.StartNow();   // 0.5.8: groups.txt and account-marks.txt, whether or not accountChecks is on
            if (!On) return;
            string path = FilePath;
            if (!File.Exists(path)) { NoFile(now); AfterRead(now); return; }
            string[] lines = null;
            string err = null;
            for (int attempt = 0; attempt < 3 && lines == null; attempt++)
            {
                try { lines = File.ReadAllLines(path); err = null; }
                catch (Exception ex) { err = ex.Message; if (attempt < 2) Thread.Sleep(100); }
            }
            Dictionary<string, Rec> read = lines != null ? Parse(lines, out err) : null;
            lock (Mem)
            {
                loaded = true;
                if (read == null)
                {
                    // Contract: "A file that exists but cannot be read is never rewritten that run: every checkmark reads off".
                    readError = err ?? "unknown";
                    startAlarm = ReadFailedText;
                }
                else foreach (KeyValuePair<string, Rec> kv in read) Recs[kv.Key] = kv.Value;
            }
            if (read == null) Alarm(ReadFailedText + " (" + err + "); fix or delete the file, then recompile");
            else ChartBridgeServer.Log("accountChecks is on: the checkmarks in accounts.txt are gate 2 (" + read.Values.Count(r => r.State == "trade") + " checked); tradeAccounts in config.txt is not read for trading");
            AfterRead(now);
        }

        // 0.5.1: accounts-detail.txt, once accounts.txt is read (or made on a first start).
        private static void AfterRead(double now)
        {
            bool ok;
            lock (Mem) ok = loaded && readError == null;
            if (ok) LoadDetails();
        }

        // NinjaTrader's process start (this NinjaTrader session), UTC ms; now when it cannot be read.
        private static double SessionStart(double now)
        {
            try
            {
                DateTime st = System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
                double ms = (st - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds;
                return ms > 0 && ms <= now ? ms : now;
            }
            catch (Exception) { return now; }
        }

        // This NinjaTrader process: its id and start ticks, or null when they cannot be read (then times decide).
        private static string ProcessSession()
        {
            try
            {
                System.Diagnostics.Process p = System.Diagnostics.Process.GetCurrentProcess();
                return p.Id.ToString(CultureInfo.InvariantCulture) + "-" + p.StartTime.ToUniversalTime().Ticks.ToString(CultureInfo.InvariantCulture);
            }
            catch (Exception) { return null; }
        }

        // A whole text file, opened so that ChartBridge or another lane may replace or delete it meanwhile (File.Replace).
        public static Func<string, string> ReadFault;   // test hook: a non-null answer for a file name fails its read (unused in NinjaTrader)

        private static string[] ReadShared(string path)
        {
            Func<string, string> fault = ReadFault;
            string why = fault != null ? fault(Path.GetFileName(path)) : null;
            if (why != null) throw new IOException(why);
            List<string> lines = new List<string>();
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (StreamReader r = new StreamReader(fs))
            {
                string l;
                while ((l = r.ReadLine()) != null) lines.Add(l);
            }
            return lines.ToArray();
        }

        // No accounts.txt. A first start (no accounts.log either: ChartBridge never kept checkmarks here) pre-checks every
        // account named in tradeAccounts. If accounts.log is there, ChartBridge wrote accounts.txt before and it went missing:
        // nothing is checked (lead's default, the safe side) and the pages are told.
        private static void NoFile(double now)
        {
            bool before = File.Exists(LogPath);
            List<string> pre = before ? new List<string>() : ChartBridgeOrders.TradeAccounts.Where(n => !ChartBridgeOrders.IsNeverTradable(n)).ToList();
            lock (Mem)
            {
                loaded = true;
                foreach (string n in pre) Recs[n] = new Rec { Name = n, State = "trade", ChangedMs = (long)now };
                dirty = true;   // the timer writes the file (never NinjaTrader's thread)
                if (before) startAlarm = "accounts.txt is missing (ChartBridge made it before: accounts.log is there): no account is checked for trading; check them again on the Accounts tab";
            }
            if (before) { Alarm(startAlarm); NoteChange("(all)", "nothing checked", "accounts.txt was missing"); }
            else
            {
                ChartBridgeServer.Log("accountChecks is on, first start: the accounts in tradeAccounts come pre-checked (" + pre.Count + "); from now on only the checkmarks count and tradeAccounts is not read again");
                foreach (string n in pre) NoteChange(n, "checked", "first start: named in tradeAccounts");
            }
        }

        // The whole file or nothing: a header, then "<state>\t<changed UTC ms>\t<name>" lines. Anything else, a name twice, or a
        // Backtest or Playback account on a line: the file cannot be read (null, with why).
        private static Dictionary<string, Rec> Parse(string[] lines, out string why)
        {
            why = null;
            Dictionary<string, Rec> d = new Dictionary<string, Rec>(StringComparer.OrdinalIgnoreCase);
            if (lines.Length == 0 || lines[0].TrimEnd('\r') != Header) { why = "the first line is not ChartBridge's header"; return null; }
            for (int i = 1; i < lines.Length; i++)
            {
                string line = lines[i].TrimEnd('\r');
                if (line.Length == 0) continue;
                string[] p = line.Split('\t');
                long ms;
                if (p.Length != 3 || (p[0] != "trade" && p[0] != "off" && p[0] != "archived") || !long.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out ms) || p[2].Trim().Length == 0 || p[2] != p[2].Trim())
                { why = "line " + (i + 1) + " is not <state> <time> <name>"; return null; }
                if (ChartBridgeOrders.IsNeverTradable(p[2])) { why = "line " + (i + 1) + " names a Backtest or Playback account"; return null; }
                if (d.ContainsKey(p[2])) { why = "line " + (i + 1) + " names an account twice"; return null; }
                d[p[2]] = new Rec { Name = p[2], State = p[0], ChangedMs = ms };
            }
            return d;
        }

        // 0.5.1: accounts-detail.txt, a header, then "connected\t<UTC ms>\t<account name>[\t<session>]" lines (when it was last
        // seen Connected, and by which NinjaTrader session: its process id and start). A line ChartBridge does not understand is
        // skipped (such as the "converted\t<UTC ms>" marker 0.5.1 and 0.5.2 wrote for the retired accounts line). A file that cannot be read (three tries, as
        // accounts.txt) is never rewritten that run: accounts are listed as they connect, and an off record's age is taken from
        // accounts.txt's changed time.
        private static void LoadDetails()
        {
            string path = DetailPath;
            if (!File.Exists(path)) return;
            string[] lines = null;
            string err = null;
            for (int attempt = 0; attempt < 3 && lines == null; attempt++)
            {
                try { lines = ReadShared(path); err = null; }
                catch (Exception ex) { err = ex.Message; if (attempt < 2) Thread.Sleep(100); }
            }
            if (lines == null)
            {
                lock (Mem) detailReadError = true;
                ChartBridgeServer.Log("accounts-detail.txt could not be read (" + err + "): it is not rewritten this run; accounts are listed as they connect");
                return;
            }
            lock (Mem)
            {
                if (lines.Length == 0 || lines[0].TrimEnd('\r') != DetailHeader) { detailDirty = true; return; }
                for (int i = 1; i < lines.Length; i++)
                {
                    string[] p = lines[i].TrimEnd('\r').Split('\t');
                    double ms;
                    if (p.Length < 2 || !double.TryParse(p[1], NumberStyles.None, CultureInfo.InvariantCulture, out ms)) continue;
                    if (p[0] == "connected" && (p.Length == 3 || p.Length == 4) && p[2].Trim().Length > 0 && !ChartBridgeOrders.IsNeverTradable(p[2]))
                    {
                        ConnectedAt[p[2]] = ms;
                        if (p.Length == 4 && p[3].Length > 0) ConnectedSession[p[2]] = p[3]; else ConnectedSession.Remove(p[2]);
                    }
                }
            }
        }

        // 0.5.1: seen Connected in this NinjaTrader session: this run, or by accounts-detail.txt (the same NinjaTrader process when
        // the saved line says which, else a time at or after NinjaTrader's start).
        private static bool SeenThisSession(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            lock (Mem)
            {
                if (EverConnected.Contains(name)) return true;
                double ms;
                if (!ConnectedAt.TryGetValue(name, out ms)) return false;
                string sid;
                if (SessionId != null && ConnectedSession.TryGetValue(name, out sid)) return sid == SessionId;
                return ms >= SessionStartMs;
            }
        }

        // 0.6.27 (plan step 5; review 2 item 1), 0.6.28: how many accounts ChartBridge knows as trading are not among `connected`
        // (the names NinjaTrader lists and has Connected now), listed or not: seen Connected this run; ticked to trade in
        // accounts.txt (with accountChecks off: named in tradeAccounts, gate 2 then); a group seat in groups.txt (a member, its own
        // rules or a personal line); the personal pick. Their positions and orders cannot be seen now (a connection that never
        // came up this run lists none of its accounts; one lost or still connecting lists them with nothing to read): the PC
        // updater's copy gate (/diag copyGate) counts them as not known. Anthony 2026-12-03 ("Ignore unticked accounts": "An
        // account unticked on ChartBridge's Accounts tab (off, not trading) never holds the copy; only ticked ones it can't see
        // do. Less upkeep; a little less strict."), applied in 0.6.28 to an account NinjaTrader lists but has not Connected as
        // well (WORK 2026-12-03: 112 listed, 100 old ones not connected): an account only off in accounts.txt, only in
        // accounts-detail.txt, or in no file at all, never counts; archived never does. accounts.txt, groups.txt or
        // personal-account.txt existing and not readable counts as one more each (what it names is not known). Backtest and
        // Playback never count. Never a name out.
        public static int KnownNotConnected(ICollection<string> connected)
        {
            HashSet<string> known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            int unread = 0;
            lock (Mem)
            {
                known.UnionWith(EverConnected);
                foreach (Rec r in Recs.Values) if (r.State == "trade") known.Add(r.Name);   // ticked only (Anthony 2026-12-03)
                if (readError != null) unread++;
            }
            if (!On) known.UnionWith(ChartBridgeOrders.TradeAccounts.ToArray());   // 0.6.28: accountChecks off: gate 2 is tradeAccounts (config.txt)
            bool seatsUnread;
            known.UnionWith(ChartBridgeGroups.SeatAccounts(out seatsUnread));
            if (seatsUnread) unread++;
            string pick = ChartBridgeBranches.PersonalPick;
            if (pick != null) known.Add(pick);
            if (ChartBridgeBranches.PersonalUnread) unread++;
            return known.Count(n => !string.IsNullOrEmpty(n) && !ChartBridgeBranches.IsNone(n) && !ChartBridgeOrders.IsNeverTradable(n) && !connected.Contains(n)) + unread;
        }

        // 0.6.27 (plan step 5): for /diag copyGate, one account: a position in any contract (long, short or a quantity; a row
        // NinjaTrader lists as null counts) and an order that may still fill (any state not done; a null row counts). Read only.
        public static void ExposureForCopy(Account a, out bool held, out bool open)
        {
            lock (a.Positions) held = a.Positions.Any(p => p == null || p.MarketPosition != MarketPosition.Flat || p.Quantity != 0);
            lock (a.Orders) open = a.Orders.Any(o => o == null || ChartBridgeOrders.AgentMayFillState(o.OrderState));
        }

        // 0.5.1: an account Connected now is marked seen (and its time kept, saved at most once an hour); then whether it has been
        // seen this session. For ChartBridgeServer.WatchAccounts (the fills) and the lists. Never Backtest or Playback.
        public static bool SeenConnected(Account a)
        {
            if (a == null || string.IsNullOrEmpty(a.Name) || ChartBridgeOrders.IsNeverTradable(a.Name)) return false;
            if (ConnectionText(a) == "connected") MarkSeen(a.Name, ChartBridgeTime.NowUtcMs());
            return SeenThisSession(a.Name);
        }

        // Returns true the first time this run (the 1 s check then starts watching it).
        private static bool MarkSeen(string name, double now)
        {
            lock (Mem)
            {
                bool first = EverConnected.Add(name);
                if (!On || !loaded || readError != null) return first;
                double was;
                string sid;
                bool had = ConnectedAt.TryGetValue(name, out was), hasSid = ConnectedSession.TryGetValue(name, out sid);
                bool same = had && (SessionId != null ? hasSid && sid == SessionId : was >= SessionStartMs);
                if (same && now <= was) return first;
                ConnectedAt[name] = had ? Math.Max(was, now) : now;   // a clock set back never moves it back
                if (SessionId != null) ConnectedSession[name] = SessionId; else ConnectedSession.Remove(name);
                if (!same || now - was >= SeenWriteMs) detailDirty = true;
                return first;
            }
        }

        // ---------------------------------------------------------- gate 2 (asked by ChartBridgeOrders.cs only when accountChecks is on)
        // Gate 2 for entries: the checkmark on, accounts.txt read, and not Gone. Gone keeps the checkmark (0.4.2), so a Gone
        // account takes no entry until it is back; then it trades again with its checkmark.
        // The saved checkmark alone (accounts.txt), Gone or not: the "trade" field (0.4.2).
        private static bool SavedChecked(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            lock (Mem) { Rec r; return loaded && readError == null && Recs.TryGetValue(name, out r) && r.State == "trade"; }
        }

        public static bool Checked(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            lock (Mem)
            {
                if (!loaded || readError != null) return false;
                Rec r;
                Live l;
                if (!Recs.TryGetValue(name, out r) || r.State != "trade") return false;
                return !(Lives.TryGetValue(name, out l) && l.Gone);
            }
        }

        private static bool Archived(string name)
        {
            lock (Mem) { Rec r; return name != null && Recs.TryGetValue(name, out r) && r.State == "archived"; }
        }

        private static bool Gone(string name, out string why)
        {
            lock (Mem) { Live l; why = null; if (name == null || !Lives.TryGetValue(name, out l) || !l.Gone) return false; why = l.GoneWhy; return true; }
        }

        // Integration: Gone for the copier (ChartBridgeCopier.IsGone skips a Gone follower); false with accountChecks off (no
        // account goes Gone then, as 0.3.8).
        public static bool IsGone(Account a) { string why; return a != null && Gone(a.Name, out why); }

        // Why an entry on this account is refused (gate 2 with the checkmark), for ChartBridgeOrders.FindAccount.
        public static string EntryRefusal(string name)
        {
            string label = string.IsNullOrEmpty(name) ? "(none)" : name, gw;
            if (string.IsNullOrEmpty(name) || ChartBridgeOrders.IsNeverTradable(name)) return "account " + label + " may not trade from the chart (never Backtest or Playback)";
            lock (Mem) { if (readError != null) return ReadFailedText; if (!loaded) return "ChartBridge is still reading accounts.txt; try again in a moment"; }
            if (Archived(name)) return "account " + name + " is archived";
            if (Gone(name, out gw)) return "account " + name + " is gone (" + gw + "): entries wait until it is back (its checkmark is kept)";
            return "account " + name + " is not checked for trading (the Accounts tab)";
        }

        // Exits (PROTOCOL.md "Gate 2 with the checkmark"): flatten, cancel, moving a ChartBridge stop or target, cancel from the
        // Working orders tab. A watched, Connected account that is not Backtest or Playback (and not archived: an archived account
        // is in no list). No checkmark needed: closing must always work.
        public static bool ExitAllowed(Account a, out string why)
        {
            why = null;
            string name = a != null ? a.Name : null;
            if (string.IsNullOrEmpty(name) || ChartBridgeOrders.IsNeverTradable(name)) { why = "account " + (name ?? "(none)") + " may not trade from the chart (never Backtest or Playback)"; return false; }
            if (Archived(name)) { why = "account " + name + " is archived"; return false; }
            string status = StatusOf(a);
            if (status != "Connected") { why = "account " + name + " is not connected (" + status + ")"; return false; }
            if (!ChartBridgeServer.EnsureWatched(a)) { why = "ChartBridge is not listening to account " + name + " yet; try again in a few seconds"; return false; }
            return true;
        }

        // Flatten with accountChecks on: the exit side of gate 2. Returns the account, or null with why.
        public static Account FindForExit(string name, out string why)
        {
            Account found = null;
            if (!string.IsNullOrEmpty(name))
                lock (Account.All) foreach (Account a in Account.All) if (a.Name != null && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) { found = a; break; }
            if (found == null) { why = "account " + (name ?? "(none)") + " is not connected in NinjaTrader"; return null; }
            return ExitAllowed(found, out why) ? found : null;
        }

        // cancel's optional "from": only "list" (the Working orders tab), and only with cancelFromList = on.
        public static string CancelFromRefusal(bool has, string from)
        {
            if (!has) return null;
            if (from != "list") return "from must be \"list\"";
            if (!CancelFromListOn) return "Cancel from the Working orders tab is off (cancelFromList = off in config.txt)";
            return null;
        }

        // The names gate 2 allows for entries, for the trading message (with accountChecks off: tradeAccounts, as in v2).
        public static List<string> CheckedNames()
        {
            List<string> names = new List<string>();
            lock (Mem) { if (!loaded || readError != null) return names; names.AddRange(Recs.Values.Where(r => r.State == "trade").Select(r => r.Name)); }
            return names.Where(n => Checked(n) && SeenThisSession(n)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();   // 0.5.1: connected this session
        }

        // ---------------------------------------------------------- what a page sees (v3: every watched account; v2: v2's scope)
        // A watched, non-archived account: in the accounts list and in a v3 page's orders and positions. 0.5.1: seen Connected this
        // NinjaTrader session (memory only: NinjaTrader's thread may ask).
        public static bool Listed(string name)
        {
            return !string.IsNullOrEmpty(name) && !ChartBridgeOrders.IsNeverTradable(name) && !Archived(name) && SeenThisSession(name);
        }

        private static bool AnyV3Page()
        {
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients()) if (IsV3(c) && ChartBridgeOrders.OriginAllowed(c.Origin)) return true;
            return false;
        }

        private static bool AnyV3Trader()
        {
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients()) if (c.Trader && IsV3(c)) return true;
            return false;
        }

        // Does any signed-in page see this account's orders and positions? (v2: tradable accounts only, exactly as 0.3.8.)
        public static bool Seen(string name) { return ChartBridgeOrders.AccountTradable(name) || (Listed(name) && AnyV3Trader()); }

        // The accounts whose orders and positions a page gets after its sign-in.
        public static List<Account> ScopeFor(ChartBridgeClient c)
        {
            List<Account> all;
            lock (Account.All) all = Account.All.ToList();
            bool v3 = IsV3(c);
            foreach (Account a in all) SeenConnected(a);   // 0.5.1: one that connected since the last check counts now (the page's thread)
            return all.Where(a => v3 ? Listed(a.Name) : ChartBridgeOrders.AccountTradable(a.Name)).ToList();
        }

        // Gate 2 for entries right now (the "tradable" flag): the checkmark (or tradeAccounts) and the master switch, Connected.
        private static bool TradableNow(string name, string connection) { return ChartBridgeOrders.AccountTradable(name) && connection == "connected"; }

        // An order message as a page should get it: a v3 page also gets "tradable" (gate 2 for entries now, Gone included),
        // (review 2 finding 9) "by" for a bot or copier order (ChartBridgeV3.OrderBy; o null: none) and "planId" for an agent's
        // entry, its legs and its flat close when ChartBridge knows the plan it came from (ChartBridgeAgents.PlanIdField).
        public static string ForPage(ChartBridgeClient c, Account a, string orderJson, Order o = null)
        {
            if (!IsV3(c) || a == null || !orderJson.EndsWith("}", StringComparison.Ordinal)) return orderJson;
            string gw, by = orderJson.Contains(",\"by\":") ? "" : ChartBridgeV3.OrderBy(o);
            string plan = orderJson.Contains(",\"planId\":") ? "" : PlanIdOf(o);
            bool tradable = !Gone(a.Name, out gw) && TradableNow(a.Name, ConnectionText(a));
            return orderJson.Substring(0, orderJson.Length - 1) + by + plan + ",\"tradable\":" + (tradable ? "true" : "false") + "}";
        }

        private static string PlanIdOf(Order o)
        {
            try { return ChartBridgeAgents.PlanIdField(o); }
            catch (Exception ex) { ChartBridgeServer.Log("order planId error: " + ex.Message); return ""; }
        }

        // A live order or position message: to every signed-in page that sees the account (NinjaTrader's thread: no lookups).
        // 0.5.1: root for a position message; each send is noted for a page whose snapshot is being built (ChartBridgeOrders.Snapshot).
        public static void SendScoped(Account a, string json, bool isOrder, Order o = null, string root = null)
        {
            string account = a.Name;
            bool tradable = ChartBridgeOrders.AccountTradable(account), listed = Listed(account);
            string v3json = null;
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients())
            {
                if (!c.Trader) continue;
                if (IsV3(c)) { if (listed) ChartBridgeOrders.NoteAndSend(c, account, isOrder ? (v3json ?? (v3json = ForPage(c, a, json, o))) : json, isOrder, o, root); }
                else if (tradable) ChartBridgeOrders.NoteAndSend(c, account, json, isOrder, o, root);
            }
        }

        // The trading message for this page: a signed-in v3 page also gets the switches.
        public static string TradingFor(ChartBridgeClient c, string tradingJson)
        {
            if (!IsV3(c) || !c.Trader || !tradingJson.EndsWith("}", StringComparison.Ordinal)) return tradingJson;
            return tradingJson.Substring(0, tradingJson.Length - 1) + ",\"switches\":" + ChartBridgeV3.SwitchesJson() + "}";
        }

        // After a page signs in: the accounts.txt alarm, if there is one.
        public static void SignedIn(ChartBridgeClient c)
        {
            string alarm;
            lock (Mem) alarm = startAlarm;
            if (alarm != null) c.Send(Status("error", alarm));
            ChartBridgeGroups.SignedIn(c);     // 0.5.8: the groups.txt alarm
            ChartBridgeBranches.SignedIn(c);   // 0.5.7: the daily reset's notes during its break
            ChartBridgeFiles.SignedIn(c);      // 0.6.3 (audit C3): a file read from its backup, or kept from the lines that read
        }

        // ---------------------------------------------------------- messages from the page
        // client (no sign-in needed), accountTrade, accountArchive (Hide), accountUnarchive (Show, 0.5.1) (gates 1, 4 and 7 first,
        // then strict keys, then the switch).
        public static void OnMessage(ChartBridgeClient client, string type, string text)
        {
            string cid = null;
            try
            {
                if (type == "client") { OnClient(client, text); return; }
                string why = ChartBridgeV3.Gate(client);
                Dictionary<string, string> m = null;
                string[] keys = type == "accountTrade" ? new[] { "type", "cid", "account", "on" } : type == "accountUnarchive" ? new[] { "type", "cid", "account" } : type == "accountPersonal" ? new[] { "type", "cid", "account", "clear" } : new[] { "type", "cid", "account", "confirm" };
                if (why == null) m = ChartBridgeV3.Flat(text, type, keys, out why);
                if (m != null) cid = ChartBridgeV3.Str(m, "cid");
                if (why == null && m.ContainsKey("cid") && cid == null) why = "cid must be a plain string";
                if (why == null && type == "accountPersonal")   // 0.6.16: the one-time pick of the personal account (works with accountChecks on or off)
                {
                    string acct = ChartBridgeV3.Str(m, "account");
                    bool clear = m.ContainsKey("clear") && m["clear"] == "true";
                    if (m.ContainsKey("account") && acct == null) why = "account must be a plain string";
                    else if (m.ContainsKey("clear") && m["clear"] != "true") why = "clear must be true (or left out)";
                    else why = ChartBridgeBranches.SetPersonal(acct, clear);
                    if (why == null) { SendAccountsNow(); client.Send(Status("info", clear ? "The personal account's pick is taken away: no account is prop." : acct + " is the personal account. Every other live account is a prop account.")); }
                    else client.Send(Reject(cid, why));
                    return;
                }
                if (why == null && !On) why = type + " is off (accountChecks = off in config.txt)";
                if (why == null) why = type == "accountTrade" ? AccountTrade(m) : type == "accountUnarchive" ? AccountUnarchive(m) : AccountArchive(m);
                if (why != null) client.Send(Reject(cid, why));
            }
            catch (Exception ex)
            {
                ChartBridgeServer.Log("accounts error: " + ex.Message);
                client.Send(Reject(cid, "ChartBridge error: " + ex.Message));
            }
        }

        // {"type":"client","v":3} (ChartBridgeV3.OnClient marks the page); then the accounts list, to ChartBridge's own page only.
        private static void OnClient(ChartBridgeClient client, string text)
        {
            if (!ChartBridgeV3.OnClient(client, text)) return;
            if (ChartBridgeOrders.OriginAllowed(client.Origin)) client.Send(AccountsJson(Snapshot(), ChartBridgeTime.NowUtcMs()));   // signed in or not
            ChartBridgeGroups.OnClient(client);   // 0.5.8: the groups, to ChartBridge's own page (signed in or not, as accounts)
            ChartBridgeV3.TellLanes(client);   // integration: a page that signed in before its client message gets each lane's v3 state now
        }

        private static string AccountTrade(Dictionary<string, string> m)
        {
            string name = ChartBridgeV3.Str(m, "account"), on = m.ContainsKey("on") ? m["on"] : null;
            if (name == null) return "accountTrade needs account (a plain string)";
            if (on != "true" && on != "false") return "on must be true or false";
            double now = ChartBridgeTime.NowUtcMs();
            if (on == "false") return Uncheck(name, now);
            // On is refused for an account that is Gone, archived, not Connected, Backtest or Playback (a Gone account keeps
            // whatever checkmark it had; 0.4.2).
            if (ChartBridgeOrders.IsNeverTradable(name)) return name + " can never trade (Backtest and Playback)";
            lock (Mem) if (readError != null) return ReadFailedText + "; nothing was changed";
            Account a = Find(name);
            if (a == null && !Known(name)) return "no account " + name;
            if (a != null) name = a.Name;
            string gw;
            if (Archived(name)) return name + " is archived (hidden); Show it first, it comes back unchecked";
            if (Gone(name, out gw)) return name + " is gone (" + gw + "); it can be checked once it is back";
            string status = a != null ? StatusOf(a) : "not in NinjaTrader";
            if (status != "Connected") return name + " is not connected (" + status + ")";
            if (!SetStateIf(name, "trade", now, st => st != "archived")) return name + " is archived (hidden); Show it first, it comes back unchecked";   // hidden meanwhile
            NoteChange(name, "checked", "by the page");
            AfterCheckmark();
            return null;
        }

        // Off is always accepted (signed in): nothing to change for an account that is unknown, archived, or already off.
        private static string Uncheck(string name, double now)
        {
            Rec r;
            bool ok;
            lock (Mem) { ok = readError == null; if (Recs.TryGetValue(name, out r)) name = r.Name; }
            if (ok && SetStateIf(name, "off", now, st => st == "trade")) NoteChange(name, "unchecked", "by the page");
            AfterCheckmark();
            return null;
        }

        // Hide (0.5.1): accepted for any account, Gone or not, that is flat with no working orders (as NinjaTrader shows it now, or
        // as ChartBridge last saw it when NinjaTrader does not list it) and is not the bot's, a copier leader or follower, or an
        // agent's. A hidden account stays archived, in NinjaTrader and healthy or not, until Show (accountUnarchive).
        private static string AccountArchive(Dictionary<string, string> m)
        {
            string name = ChartBridgeV3.Str(m, "account"), confirm = m.ContainsKey("confirm") ? m["confirm"] : null;
            if (name == null) return "accountArchive needs account (a plain string)";
            if (confirm != "true") return "Archive needs confirm: true (the page asks Anthony first)";
            lock (Mem) if (readError != null) return ReadFailedText + "; nothing was changed";
            if (ChartBridgeOrders.IsNeverTradable(name)) return name + " is never listed (Backtest and Playback)";
            Account a = Find(name);
            if (a != null) name = a.Name;
            else lock (Mem) { Rec r; if (Recs.TryGetValue(name, out r)) name = r.Name; }
            if (Archived(name)) return name + " is archived already";
            if (a == null && !Known(name)) return "no account " + name;
            // 0.6.10 (the account lifecycle, D2): a member of a group leaves it in the same step (ChartBridgeGroups.HideAndLeave, under the
            // groups lock order); the claims files are read first, outside those locks
            Claims claims = ReadClaims();
            bool done = false;
            string key = name, stale = a == null && LastSeen(name) == "busy" ? "; NinjaTrader does not list it and it was last seen with a position or working orders: if NinjaTrader lists it again holding anything, it is listed again by itself (unchecked) so its exits work" : "";
            string why = ChartBridgeGroups.HideAndLeave(key, a, () => { bool unsure; return HideRefusal(key, a, claims, out unsure); }, () =>
            {
                if (!SetStateIf(key, "archived", ChartBridgeTime.NowUtcMs(), st => st != "archived")) return key + " is archived already";
                done = true;
                NoteChange(key, "archived", "by the page" + stale);
                return null;
            });
            if (done) AfterCheckmark();
            return why;
        }

        // Show (0.5.1): an archived account back, active and unchecked. It is listed once it has been seen Connected this session.
        private static string AccountUnarchive(Dictionary<string, string> m)
        {
            string name = ChartBridgeV3.Str(m, "account");
            if (name == null) return "accountUnarchive needs account (a plain string)";
            lock (Mem) if (readError != null) return ReadFailedText + "; nothing was changed";
            Account a = Find(name);
            lock (Mem) { Rec r; if (Recs.TryGetValue(name, out r)) name = r.Name; else if (a != null) name = a.Name; }
            if (!Archived(name)) return Known(name) || a != null ? name + " is not archived" : "no account " + name;
            double now = ChartBridgeTime.NowUtcMs();
            if (!SetStateIf(name, "off", now, st => st == "archived")) return name + " is not archived";
            lock (Mem)
            {
                Live l;
                if (Lives.TryGetValue(name, out l)) { l.Gone = false; l.GoneWhy = null; l.GoneSince = 0; l.BadSince = -1; }
            }
            // 0.6.10 (audit 5): an account not seen Connected this NinjaTrader session is not listed until it is; it is said so (to the
            // pages too, as a status line) and the accounts message carries it in notListed until then, so it never just vanishes
            bool seen = SeenThisSession(name);
            NoteChange(name, "shown", "by the page; unchecked" + (seen ? "" : "; listed once NinjaTrader has it connected this session"));
            AfterCheckmark();
            if (!seen) Info(name + " is shown again: it is listed once NinjaTrader has it connected this session (until then it is under Not in NinjaTrader now on the Accounts tab), unchecked");
            return null;
        }

        // Why this account may not be hidden now, or null. unsure: a file could not be read (it may be fine a moment later).
        private static string HideRefusal(string name, Account a, Claims claims, out bool unsure)
        {
            unsure = false;
            // 0.6.10 (the account lifecycle): an account NinjaTrader does not list at all (a == null) is no longer held by what it was last
            // seen with (a blown eval the firm took away stayed "busy" for good): it may be hidden, and if NinjaTrader lists it again
            // holding anything it is listed again at once, unchecked, so its exits work (CheckGone). What NinjaTrader lists is read now.
            if (a != null && Busy(a))
                return name + " has a position or working orders: only a flat account can be hidden (exits always work)";
            string claim = claims.Why(name, out unsure);
            return claim != null ? claim + ": it cannot be hidden" : null;
        }

        private static string LastSeen(string name) { lock (Mem) { Live l; return Lives.TryGetValue(name, out l) && l.Busy ? "busy" : null; } }

        // A position on any instrument or any order not filled, cancelled or rejected. Unreadable: busy (the safe side).
        private static bool Busy(Account a)
        {
            try
            {
                List<Position> ps;
                lock (a.Positions) ps = a.Positions.ToList();
                foreach (Position p in ps) if (p != null && p.MarketPosition != MarketPosition.Flat && p.Quantity != 0) return true;
                List<Order> os;
                lock (a.Orders) os = a.Orders.ToList();
                foreach (Order o in os) if (o != null && o.OrderState != OrderState.Filled && o.OrderState != OrderState.Cancelled && o.OrderState != OrderState.Rejected) return true;
                return false;
            }
            catch (Exception) { return true; }
        }

        // Whose accounts are taken, for Hide and the conversion: the bot's (on: its memory; off: bot-account.txt, Sim101 when
        // there is none), a copier leader or follower (on: its memory; off: copier.txt), an agent's chosen account (the agent
        // channel's memory, and every agent-<id>-account.txt, on or off). Read once per check (a page action reads its own) from
        // copies kept by each file's time stamp; a file is opened so its owner can replace it meanwhile. A file that cannot be
        // read or understood counts against every account (ChartBridge cannot tell) and is read again next time.
        private sealed class Claims
        {
            public string Bot, BotError, CopierError, AgentError;
            public bool CopierOn;
            public readonly HashSet<string> Leader = new HashSet<string>(StringComparer.OrdinalIgnoreCase), Followers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            public readonly Dictionary<string, string> Agent = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);   // account to agent id

            public string Why(string name, out bool unsure)
            {
                unsure = true;
                if (BotError != null) return BotError + ", so ChartBridge cannot tell whether " + name + " is the bot's account";
                unsure = false;
                if (Bot != null && Bot.Equals(name, StringComparison.OrdinalIgnoreCase)) return name + " is the bot's account (the Bot tab)";
                if (CopierOn)
                {
                    string r = ChartBridgeCopier.AgentAccountRefusal(name);   // the copier's memory
                    if (r != null) { unsure = r.StartsWith("copier.txt could not be read", StringComparison.Ordinal); return r; }
                }
                else
                {
                    if (CopierError != null) { unsure = true; return CopierError + ", so ChartBridge cannot tell whether " + name + " is the copier's"; }
                    if (Leader.Contains(name)) return name + " is the copier's leader";
                    if (Followers.Contains(name)) return name + " is a copier follower";
                }
                string id = ChartBridgeAgents.AgentOfAccount(name);
                if (id != null || Agent.TryGetValue(name, out id)) return name + " is agent " + id + "'s account (the Agent tab)";
                if (AgentError != null) { unsure = true; return AgentError + ", so ChartBridge cannot tell whether " + name + " is an agent's account"; }
                return null;
            }
        }

        private sealed class FileCopy { public DateTime Stamp; public long Length; public string[] Lines; }
        private static readonly object CopyLock = new object();
        private static readonly Dictionary<string, FileCopy> Copies = new Dictionary<string, FileCopy>(StringComparer.OrdinalIgnoreCase);
        private static DateTime agentDirStamp = DateTime.MinValue;
        private static string[] agentFiles;

        // A file's lines, read again only when its time stamp or length changed; null when there is no file. Throws when it
        // cannot be read (nothing kept: read again next time).
        private static string[] Cached(string path)
        {
            FileInfo fi = new FileInfo(path);
            if (!fi.Exists) { lock (CopyLock) Copies.Remove(path); return null; }
            DateTime stamp = fi.LastWriteTimeUtc;
            long length = fi.Length;
            lock (CopyLock) { FileCopy c; if (Copies.TryGetValue(path, out c) && c.Stamp == stamp && c.Length == length) return c.Lines; }
            string[] lines = ReadShared(path);
            lock (CopyLock) Copies[path] = new FileCopy { Stamp = stamp, Length = length, Lines = lines };
            return lines;
        }

        // "account<TAB>name" after # lines (bot-account.txt and agent-<id>-account.txt), or null when not understood.
        private static string AccountLine(string[] lines)
        {
            string found = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('\t');
                if (found == null && p.Length == 2 && p[0] == "account" && p[1].Length > 0) found = p[1];
                else return null;
            }
            return found;
        }

        // 0.6.0: "group<TAB>gN" after # lines (agent-<id>-account.txt for an agent on a group), or null.
        private static string GroupLine(string[] lines)
        {
            string found = null;
            foreach (string raw in lines)
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] p = line.Split('\t');
                if (found == null && p.Length == 2 && p[0] == "group" && System.Text.RegularExpressions.Regex.IsMatch(p[1], "^g[1-9][0-9]{0,8}$")) found = p[1];
                else return null;
            }
            return found;
        }

        private static Claims ReadClaims()
        {
            Claims c = new Claims();
            string folder = ChartBridgeConfig.Folder;
            if (ChartBridgeBot.Enabled) c.Bot = ChartBridgeBot.BotAccount;
            else
            {
                try
                {
                    string[] lines = Cached(Path.Combine(folder, "bot-account.txt"));
                    c.Bot = lines == null ? ChartBridgeBot.DefaultAccount : AccountLine(lines);
                    if (c.Bot == null) c.BotError = "bot-account.txt cannot be understood";
                }
                catch (Exception ex) { c.BotError = "bot-account.txt could not be read (" + ex.Message + ")"; }
            }
            c.CopierOn = ChartBridgeCopier.Enabled;
            if (!c.CopierOn)
            {
                try
                {
                    string[] lines = Cached(Path.Combine(folder, "copier.txt"));
                    if (lines != null)
                        foreach (string raw in lines)
                        {
                            string[] p = raw.Split('\t');
                            if (p.Length == 2 && p[0] == "leader" && p[1].Length > 0) c.Leader.Add(p[1]);
                            else if (p.Length == 6 && p[0] == "follower" && p[1].Length > 0) c.Followers.Add(p[1]);
                        }
                }
                catch (Exception ex) { c.CopierError = "copier.txt could not be read (" + ex.Message + ")"; }
            }
            try
            {
                string[] files = null;
                if (Directory.Exists(folder))
                {
                    DateTime ds = Directory.GetLastWriteTimeUtc(folder);
                    lock (CopyLock) { if (agentFiles != null && ds == agentDirStamp) files = agentFiles; }
                    if (files == null)
                    {
                        files = Directory.GetFiles(folder, "agent-*-account.txt");
                        lock (CopyLock) { agentFiles = files; agentDirStamp = ds; }
                    }
                }
                foreach (string f in files ?? new string[0])
                {
                    string file = Path.GetFileName(f), id = file.Substring(6, file.Length - 6 - "-account.txt".Length);
                    string[] lines;
                    try { lines = Cached(f); }
                    catch (Exception ex) { c.AgentError = file + " could not be read (" + ex.Message + ")"; continue; }
                    if (lines == null) continue;   // deleted since the listing
                    string gid = GroupLine(lines);   // 0.6.0: an agent on a group claims every member
                    if (gid != null)
                    {
                        if (ChartBridgeGroups.Unreadable()) { c.AgentError = "groups.txt could not be read (agent " + id + " trades a group)"; continue; }
                        foreach (string m in ChartBridgeGroups.MembersOf(gid) ?? new List<string>()) if (!c.Agent.ContainsKey(m)) c.Agent[m] = id;
                        continue;
                    }
                    string acct = AccountLine(lines);
                    if (acct == null) { c.AgentError = file + " cannot be understood"; continue; }
                    if (!c.Agent.ContainsKey(acct)) c.Agent[acct] = id;
                }
            }
            catch (Exception ex) { c.AgentError = "the agent account files could not be listed (" + ex.Message + ")"; }
            return c;
        }

        private static bool Known(string name) { lock (Mem) return Recs.ContainsKey(name) || Lives.ContainsKey(name); }

        // 0.5.1: the state changes only if it still is what the caller expects (checked under the lock), so a change made by
        // another thread in between is never overwritten. A new record for an account with a connected time saves that too.
        private static bool SetStateIf(string name, string state, double now, Func<string, bool> expected)
        {
            lock (Mem)
            {
                Rec r;
                bool had = Recs.TryGetValue(name, out r);
                if (!expected(had ? r.State : null)) return false;
                if (!had) { Recs[name] = r = new Rec { Name = name }; if (ConnectedAt.ContainsKey(name)) detailDirty = true; }
                r.State = state; r.ChangedMs = (long)now; dirty = true;
                return true;
            }
        }

        // After any checkmark change: saved, then every v3 own page gets accounts and every signed-in page gets trading again
        // (its accounts list is gate 2 now). On the page's thread or the timer's, never NinjaTrader's.
        private static void AfterCheckmark()
        {
            Save();
            FlushLog();
            SendAccounts(AccountsJson(Snapshot(), ChartBridgeTime.NowUtcMs()), true);
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients())
                if (c.Trader) c.Send(TradingFor(c, ChartBridgeOrders.TradingJson(true, null)));
            TellNewlyListed();
        }

        // 0.5.1: an account that became listed (its first sighting, Show, or back from the archive) since the last look: every
        // signed-in v3 page gets that account's working orders (one order message each, never a full list: see SendScopeAgain)
        // and its positions (it got none while the account was not listed).
        private static void TellNewlyListed()
        {
            List<Account> all = Snapshot();
            HashSet<string> fresh = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            lock (ListedLock)
            {
                HashSet<string> now = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (Account a in all) if (Listed(a.Name)) now.Add(a.Name);
                foreach (string n in now) if (!ListedBefore.Contains(n)) fresh.Add(n);
                ListedBefore.Clear(); ListedBefore.UnionWith(now);
            }
            if (fresh.Count == 0) return;
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients())
                if (c.Trader && IsV3(c)) ChartBridgeOrders.SendScopeAgain(c, fresh);
        }

        // ---------------------------------------------------------- every second: Gone, the file, the accounts message
        public static void Tick(double now)
        {
            if (Interlocked.CompareExchange(ref ticking, 1, 0) != 0) return;
            try
            {
                List<Account> all = Snapshot();
                bool changed = false;
                bool track;
                foreach (Account a in all)   // 0.5.1: seen Connected; watched (fills, order and position events) from its first sighting
                    if (a.Name != null && !ChartBridgeOrders.IsNeverTradable(a.Name) && ConnectionText(a) == "connected")
                    {
                        MarkSeen(a.Name, now);
                        if (!ChartBridgeServer.IsWatched(a)) ChartBridgeServer.EnsureWatched(a);
                    }
                lock (Mem) track = loaded && readError == null;
                if (On && track) changed = Prune(now) | CheckGone(all, now);
                Save();
                FlushLog();
                if (changed) AfterCheckmark();
                else
                {
                    if (AnyV3Page()) SendAccounts(AccountsJson(all, now), false);   // money and positions: at most once a second
                    else lock (Mem) lastAccountsJson = null;
                    TellNewlyListed();
                }
                try { ChartBridgeGroups.Tick(all, now); } catch (Exception ex) { ChartBridgeServer.Log("groups check error: " + ex.Message); }   // 0.5.8: the marks and the groups message
                try { ChartBridgeLegion.Tick(all, now); } catch (Exception ex) { ChartBridgeServer.Log("Legion feed error: " + ex.Message); }   // 0.8.0: this PC's state to Legion (ChartBridgeLegion.cs), after the groups
            }
            finally { Interlocked.Exchange(ref ticking, 0); }
        }

        private static List<Account> Snapshot()
        {
            lock (Account.All) return Account.All.ToList();
        }

        private static Account Find(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            lock (Account.All) foreach (Account a in Account.All) if (a.Name != null && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)) return a;
            return null;
        }

        // Every account to list or watch for Gone: 0.5.1, those seen Connected this NinjaTrader session, whether NinjaTrader lists
        // them now or not (an account whose connection is not up is not always in Account.All; it shows as disconnected).
        // Accounts NinjaTrader remembers but never connected this session are never listed, nor written to accounts.txt.
        private static List<string> Names(List<Account> all, bool withArchived)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Account a in all) if (a.Name != null && !ChartBridgeOrders.IsNeverTradable(a.Name) && SeenThisSession(a.Name)) names.Add(a.Name);
            lock (Mem) foreach (Rec r in Recs.Values) if ((withArchived || r.State != "archived") && SeenThisSession(r.Name)) names.Add(r.Name);
            if (!withArchived) names.RemoveWhere(Archived);
            return names.OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
        }

        // 0.5.1: a plain off record not seen Connected for PruneMs (by accounts-detail.txt, else its changed time in accounts.txt)
        // is forgotten, logged. Never a trade or archived record, never one seen this session. Once an hour.
        private static bool Prune(double now)
        {
            List<string> gone = new List<string>();
            lock (Mem)
            {
                if (lastPruneMs >= 0 && now - lastPruneMs < PruneEveryMs) return false;
                lastPruneMs = now;
                foreach (Rec r in Recs.Values)
                {
                    if (r.State != "off" || EverConnected.Contains(r.Name)) continue;
                    double at;
                    double last = Math.Max(r.ChangedMs, ConnectedAt.TryGetValue(r.Name, out at) ? at : 0);
                    if (last >= SessionStartMs || now - last < PruneMs) continue;
                    gone.Add(r.Name);
                }
                foreach (string n in gone) { Recs.Remove(n); Lives.Remove(n); ConnectedAt.Remove(n); }
                if (gone.Count > 0) { dirty = true; detailDirty = true; }
            }
            foreach (string n in gone) NoteChange(n, "forgotten", "off and not seen connected for 30 days");
            return gone.Count > 0;
        }

        // Gone (PROTOCOL.md "Gone"): disconnected (after it was connected) or disabled for GraceMs without a break. At that
        // moment the pages are told and the change is logged; its checkmark is kept (0.4.2: ChartBridge never clears one) and
        // entries wait. When it comes back healthy it is listed as active again and trades with its checkmark. 0.5.1: only
        // accounts seen Connected this session (Names); an archived one stays archived until Show, except that one NinjaTrader
        // shows with a position or working orders is listed again at once, unchecked (exits need a listed account). Returns
        // true when a state changed.
        private static bool CheckGone(List<Account> all, double now)
        {
            bool changed = false;
            List<string> warn = new List<string>(), back = new List<string>();
            List<string[]> notes = new List<string[]>();   // logged after Mem is released
            foreach (string listed in Names(all, true))
            {
                string name = listed;
                Account a = all.FirstOrDefault(x => x.Name != null && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                string why = BadWhy(name, a);   // NinjaTrader calls, outside Mem
                bool upNow = a != null && ConnectionText(a) == "connected", busy = a != null && Busy(a);
                lock (Mem)
                {
                    Live l;
                    if (!Lives.TryGetValue(name, out l)) Lives[name] = l = new Live();
                    Rec r;
                    if (!Recs.TryGetValue(name, out r)) { Recs[name] = r = new Rec { Name = name, State = "off", ChangedMs = (long)now }; dirty = true; if (ConnectedAt.ContainsKey(name)) detailDirty = true; }   // seen Connected: kept in accounts.txt, unchecked; its connected time saved with it
                    if (a != null) l.Busy = busy;
                    if (r.State == "archived")
                    {
                        if (busy)
                        {
                            r.State = "off"; r.ChangedMs = (long)now; dirty = true; l.Gone = false; l.GoneWhy = null; l.BadSince = -1; changed = true;
                            notes.Add(new[] { name, "back from the archive", "NinjaTrader shows a position or working orders on it; unchecked" });
                            warn.Add(name + " was archived, but NinjaTrader shows a position or working orders on it: it is listed again (unchecked) so its exits work");
                        }
                        continue;
                    }
                    if (why == null)
                    {
                        l.BadSince = -1;
                        if (l.Gone)
                        {
                            l.Gone = false; l.GoneWhy = null; l.GoneSince = 0; changed = true;
                            bool on = r.State == "trade";
                            notes.Add(new[] { name, "active again", on ? "healthy again; checked: entries are taken again" : "healthy again; not checked for trading" });
                            back.Add(name + " is back (" + (upNow ? "connected" : "healthy") + "): " + (on ? "its checkmark is kept, entries are taken again" : "it is not checked for trading"));
                        }
                        continue;
                    }
                    if (l.Gone) continue;
                    if (l.BadSince < 0) { l.BadSince = now; continue; }   // the grace starts with the first bad reading
                    if (now - l.BadSince < GraceMs) continue;
                    l.Gone = true; l.GoneWhy = why; l.GoneSince = (long)now; changed = true;   // the checkmark is not touched (0.4.2)
                    bool wasChecked = r.State == "trade";
                    notes.Add(new[] { name, "gone", why + " for " + (GraceMs / 1000).ToString(CultureInfo.InvariantCulture) + " s" + (wasChecked ? "; the checkmark is kept: entries wait until it is back" : "") });
                    warn.Add(name + " is gone (" + WhyWords(why) + " for " + (GraceMs / 1000).ToString(CultureInfo.InvariantCulture) + " s): entries wait until it is back" + (wasChecked ? "; its checkmark is kept" : ""));
                }
            }
            foreach (string[] n in notes) NoteChange(n[0], n[1], n[2]);
            foreach (string w in warn) Warn(w);
            foreach (string x in back) Info(x);
            return changed;
        }

        private static string WhyWords(string why)
        {
            if (why == "disabled") return "disabled in NinjaTrader";
            return "disconnected";
        }

        // What makes an account Gone now, or null when it is healthy.
        // Lead's default (2026-10-07): Anthony signs the prop accounts in by hand after NinjaTrader opens, so an account that has
        // not been Connected yet is never Gone for being disconnected: it keeps its saved checkmark and every order to it is
        // refused by the normal gates (not Connected) until it connects. 0.5.1: it is not listed at all until it has been seen
        // Connected this NinjaTrader session (Names). Once it has been Connected, a drop counts, and so does disabled, after the
        // grace. NinjaTrader's trailing
        // drawdown never makes an account Gone (0.4.2, Anthony: its figure drifts once a prop account passes the drawdown
        // lock; the Room column shows it, ChartBridge never acts on it).
        private static string BadWhy(string name, Account a)
        {
            bool up = a != null && ConnectionText(a) == "connected";
            if (up) lock (Mem) EverConnected.Add(name);
            if (IsDisabled(name)) return "disabled";
            if (!up) return WasConnected(name) ? "disconnected" : null;
            return null;
        }

        // ---------------------------------------------------------- the accounts message
        public static string AccountsJson(List<Account> all, double now)
        {
            foreach (Account a in all) SeenConnected(a);   // 0.5.1: one Connected now counts at once (never NinjaTrader's thread here)
            StringBuilder b = new StringBuilder("{\"type\":\"accounts\",\"list\":[");
            bool first = true;
            Claims claims = On ? ReadClaims() : null;   // 0.5.1: once per message (cached copies)
            foreach (string name in Names(all, false))
            {
                Account a = all.FirstOrDefault(x => x.Name != null && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                if (!first) b.Append(','); first = false;
                AccountJson(b, name, a, claims);
            }
            b.Append("],\"archived\":[");
            List<Rec> archived;
            lock (Mem) archived = Recs.Values.Where(r => r.State == "archived").OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase).Select(r => new Rec { Name = r.Name, State = r.State, ChangedMs = r.ChangedMs }).ToList();
            for (int i = 0; i < archived.Count; i++)
                b.Append(i > 0 ? "," : "").Append("{\"name\":").Append(CbJson.Str(archived[i].Name)).Append(",\"at\":").Append(archived[i].ChangedMs.ToString(CultureInfo.InvariantCulture)).Append('}');
            // 0.6.10 (audit 5, the account lifecycle): every account accounts.txt keeps, not hidden, that is not listed because NinjaTrader
            // has not had it connected this session (a Show of one, or an account the firm took away): its name, its checkmark and when
            // it was last seen connected (UTC ms, null when not known). Off records not seen for 30 days are forgotten (Prune).
            b.Append("],\"notListed\":[");
            List<string[]> unseen = new List<string[]>();
            lock (Mem)
                foreach (Rec r in Recs.Values.OrderBy(r => r.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if (r.State == "archived" || ChartBridgeOrders.IsNeverTradable(r.Name) || SeenThisSession(r.Name)) continue;   // Mem is taken again inside: the same thread
                    double at;
                    bool had = ConnectedAt.TryGetValue(r.Name, out at);
                    unseen.Add(new[] { r.Name, r.State, had ? ((long)at).ToString(CultureInfo.InvariantCulture) : "null" });
                }
            for (int i = 0; i < unseen.Count; i++)
                b.Append(i > 0 ? "," : "").Append("{\"name\":").Append(CbJson.Str(unseen[i][0])).Append(",\"trade\":").Append(unseen[i][1] == "trade" ? "true" : "false").Append(",\"lastConnected\":").Append(unseen[i][2]).Append('}');
            // prop accounts: whether a personal account is picked; each row carries its own personal and prop
            return b.Append("],\"personalNamed\":").Append(ChartBridgeBranches.PersonalNamed ? "true" : "false")
                    .Append(",\"propBy\":").Append(ChartBridgeBranches.PersonalNamed ? "\"personal\"" : ChartBridgeBranches.PropKnown ? "\"ledger\"" : "null")   // 0.8.1: what decides prop here
                    .Append('}').ToString();
        }

        private static void AccountJson(StringBuilder b, string name, Account a, Claims claims)
        {
            string connection = a == null ? "disconnected" : ConnectionText(a);
            bool trade = On ? SavedChecked(name) : ChartBridgeOrders.TradeAccounts.Any(t => t.Equals(name, StringComparison.OrdinalIgnoreCase));
            string goneWhy;
            bool gone = Gone(name, out goneWhy);
            long goneSince;
            lock (Mem) { Live l; goneSince = Lives.TryGetValue(name, out l) && l.Gone ? l.GoneSince : 0; }
            bool up = connection == "connected";
            double? balance = up ? Item(a, AccountItem.CashValue) : null;
            double? realized = up ? Item(a, AccountItem.RealizedProfitLoss) : null;
            double? unrealized = up ? Item(a, AccountItem.UnrealizedProfitLoss) : null;
            double? pnl = realized.HasValue && unrealized.HasValue ? realized.Value + unrealized.Value : (double?)null;
            bool yet = WasConnected(name);
            string ddWhy = yet ? "the account is not connected" : "the account is not connected yet", dlWhy = ddWhy;
            double? room = up ? RoomDrawdown(a, out ddWhy) : null;
            if (up) dlWhy = "NinjaTrader reports the daily loss limit only as the share already used (its Accounts tab), not as dollars left; ChartBridge does not estimate it";
            string hideWhy;   // 0.5.1: Hide on the page (accountArchive), null when it would be accepted now
            lock (Mem) hideWhy = !On ? "accountChecks is off" : readError != null ? ReadFailedText : null;
            bool unsure;
            if (hideWhy == null) hideWhy = HideRefusal(name, a, claims, out unsure);
            b.Append("{\"name\":").Append(CbJson.Str(name))
             .Append(",\"sim\":").Append(a != null && IsSim(a) ? "true" : "false")
             .Append(",\"connection\":").Append(CbJson.Str(connection))
             .Append(",\"trade\":").Append(trade ? "true" : "false")
             .Append(",\"tradable\":").Append(!gone && TradableNow(name, connection) ? "true" : "false")
             .Append(",\"state\":").Append(gone ? "\"gone\"" : "\"active\"")
             .Append(",\"goneWhy\":").Append(gone ? CbJson.Str(goneWhy) : "null")
             .Append(",\"goneSince\":").Append(gone ? goneSince.ToString(CultureInfo.InvariantCulture) : "null")
             .Append(",\"balance\":").Append(Money(balance))
             .Append(",\"pnlToday\":").Append(Money(pnl))
             .Append(",\"realizedToday\":").Append(Money(realized))
             .Append(",\"unrealized\":").Append(Money(unrealized))
             .Append(",\"positions\":[").Append(a != null ? PositionsJson(a) : "").Append(']')
             .Append(a != null ? ChartBridgeLegion.BracketField(a) : "")
             .Append(",\"roomDrawdown\":").Append(Money(room))
             .Append(",\"roomDrawdownWhy\":").Append(room.HasValue ? "null" : CbJson.Str(ddWhy))
             .Append(",\"roomDailyLoss\":null")
             .Append(",\"roomDailyLossWhy\":").Append(CbJson.Str(dlWhy))
             .Append(",\"canHide\":").Append(hideWhy == null ? "true" : "false")
             .Append(",\"hideWhy\":").Append(hideWhy == null ? "null" : CbJson.Str(hideWhy));
            ChartBridgeGroups.AppendAccountFields(b, name, a);   // 0.5.8: group, myFloor, myDailyLoss, floor, roomFloor, roomDaily, targetLeft, src, why
            b.Append(",\"personal\":").Append(ChartBridgeBranches.IsPersonal(name) ? "true" : "false")   // prop accounts: the one Anthony picked on the page; prop: every other live account (both false with no pick)
             .Append(",\"prop\":").Append(ChartBridgeBranches.IsProp(name) ? "true" : "false");
            b.Append(",\"unserved\":[").Append(a != null ? UnservedJson(a) : "").Append(']');   // 0.6.6 (the review): what Flatten every account cannot cover
            b.Append('}');
        }

        // 0.6.6 (the review): the contracts the account holds or has working orders in that ChartBridge does not serve (no flatten from the
        // page can reach them), each once by its contract name, for the page's "not covered (not served by ChartBridge)".
        private static string UnservedJson(Account a)
        {
            SortedSet<string> names = new SortedSet<string>(StringComparer.Ordinal);
            try
            {
                List<Position> ps;
                lock (a.Positions) ps = a.Positions.ToList();
                foreach (Position p in ps) if (p != null && p.Instrument != null && p.Quantity != 0 && p.MarketPosition != MarketPosition.Flat && ChartBridgeServer.RootFor(p.Instrument) == null) names.Add(p.Instrument.FullName ?? "?");
                List<Order> os;
                lock (a.Orders) os = a.Orders.ToList();
                foreach (Order o in os) if (o != null && o.Instrument != null && ChartBridgeOrders.IsWorking(o.OrderState) && ChartBridgeServer.RootFor(o.Instrument) == null) names.Add(o.Instrument.FullName ?? "?");
            }
            catch (Exception) { return ""; }
            return string.Join(",", names.Select(x => CbJson.Str(x)));
        }

        private static string Money(double? v) { return v.HasValue ? CbJson.Num(Math.Round(v.Value, 2)) : "null"; }

        private static string PositionsJson(Account a)
        {
            List<Position> positions;
            try { lock (a.Positions) positions = a.Positions.ToList(); } catch (Exception) { return ""; }
            List<string> items = new List<string>();
            foreach (Position p in positions)
            {
                string root = ChartBridgeServer.RootFor(p.Instrument);
                int signed = p.MarketPosition == MarketPosition.Long ? p.Quantity : p.MarketPosition == MarketPosition.Short ? -p.Quantity : 0;
                if (root == null || signed == 0) continue;
                items.Add("{\"root\":" + CbJson.Str(root) + ",\"name\":" + CbJson.Str(p.Instrument.FullName) + ",\"qty\":" + signed + ",\"avgPrice\":" + CbJson.Num(p.AveragePrice) + "}");
            }
            return string.Join(",", items);
        }

        // 0.5.8: after a group change (ChartBridgeGroups): the accounts message at once.
        public static void SendAccountsNow() { SendAccounts(AccountsJson(Snapshot(), ChartBridgeTime.NowUtcMs()), true); }

        // To every v3 page on ChartBridge's own origin, signed in or not. Unchanged text is not sent again unless forced.
        private static void SendAccounts(string json, bool force)
        {
            lock (Mem) { if (!force && json == lastAccountsJson) return; lastAccountsJson = json; }
            foreach (ChartBridgeClient c in ChartBridgeServer.AllClients())
                if (IsV3(c) && ChartBridgeOrders.OriginAllowed(c.Origin)) c.Send(json);
        }

        // ---------------------------------------------------------- what NinjaTrader reports (see the top of this file)
        private static readonly object TrailingItem = ItemNamed("TrailingMaxDrawdown");

        private static object ItemNamed(string name)
        {
            try { return Enum.IsDefined(typeof(AccountItem), name) ? Enum.Parse(typeof(AccountItem), name) : null; } catch (Exception) { return null; }
        }

        // One AccountItem value, or null when NinjaTrader gives none (an error, NaN).
        private static double? Item(Account a, AccountItem item)
        {
            if (a == null) return null;
            try
            {
                double v = a.Get(item, a.Denomination);
                return double.IsNaN(v) || double.IsInfinity(v) ? (double?)null : v;
            }
            catch (Exception) { return null; }
        }

        // Dollars left before the trailing drawdown, as NinjaTrader's "Trailing max drawdown" ("the remaining value"), or null
        // with why. Get answers 0 for an account whose connection reports none, so 0 counts only after a non-zero value for this
        // account this run (then 0 or below means the room is used up).
        public static double? RoomDrawdown(Account a, out string why)
        {
            why = null;
            if (TrailingItem == null) { why = "this NinjaTrader has no trailing drawdown value (no TrailingMaxDrawdown account item)"; return null; }
            double v;
            try { v = a.Get((AccountItem)TrailingItem, a.Denomination); }
            catch (Exception ex) { why = "NinjaTrader could not give the trailing drawdown (" + ex.Message + ")"; return null; }
            if (double.IsNaN(v) || double.IsInfinity(v)) { why = "NinjaTrader does not report a trailing drawdown for this account"; return null; }
            lock (Mem)
            {
                if (v != 0) DrawdownSeen.Add(a.Name);
                else if (!DrawdownSeen.Contains(a.Name)) { why = "NinjaTrader does not report a trailing drawdown for this account (it shows 0, as it does when none is set)"; return null; }
            }
            return v;
        }

        // NinjaTrader's simulator: the account's Provider is Simulator. Read by reflection; unknown is false (the safe side).
        public static bool IsSim(Account a)
        {
            try
            {
                PropertyInfo p = a.GetType().GetProperty("Provider", BindingFlags.Public | BindingFlags.Instance);
                object v = p != null ? p.GetValue(a, null) : null;
                return v != null && v.ToString() == "Simulator";
            }
            catch (Exception) { return false; }
        }

        private static string StatusOf(Account a)
        {
            try { return a.Connection == null ? "no connection" : a.Connection.Status.ToString(); } catch (Exception ex) { return "unknown: " + ex.Message; }
        }

        // connected, connecting, lost (NinjaTrader retrying) or disconnected.
        public static string ConnectionText(Account a)
        {
            string s = StatusOf(a);
            if (s == "Connected") return "connected";
            if (s == "Connecting") return "connecting";
            if (s == "ConnectionLost") return "lost";
            return "disconnected";
        }

        private static bool WasConnected(string name) { return SeenThisSession(name); }   // 0.5.1: seen Connected this NinjaTrader session

        private static bool IsDisabled(string name)
        {
            lock (Mem) { string t; return name != null && StatusText.TryGetValue(name, out t) && string.Equals(t, "Disabled", StringComparison.OrdinalIgnoreCase); }
        }

        // Account.AccountStatusUpdate (static, documented): e.Account and e.Status, read by reflection so this compiles on every
        // NinjaTrader 8 release. Only the text is kept; the 1 s check decides.
        private static EventInfo statusEvent;
        private static Delegate statusHandler;

        private static void WatchStatus()
        {
            try
            {
                EventInfo ev = typeof(Account).GetEvent("AccountStatusUpdate", BindingFlags.Public | BindingFlags.Static);
                if (ev == null) { ChartBridgeServer.Log("account status events not found; a disabled account is not seen as Gone (only a disconnected one)"); return; }
                MethodInfo mi = typeof(ChartBridgeAccounts).GetMethod("OnAccountStatus", BindingFlags.NonPublic | BindingFlags.Static);
                Delegate d = Delegate.CreateDelegate(ev.EventHandlerType, mi);
                ev.AddEventHandler(null, d);
                statusEvent = ev; statusHandler = d;
            }
            catch (Exception ex) { ChartBridgeServer.Log("could not watch account status events (" + ex.Message + "); a disabled account is not seen as Gone"); }
        }

        private static void UnwatchStatus()
        {
            try { if (statusEvent != null && statusHandler != null) statusEvent.RemoveEventHandler(null, statusHandler); } catch (Exception) { }
            statusEvent = null; statusHandler = null;
        }

        private static void OnAccountStatus(object sender, EventArgs e)
        {
            try
            {
                PropertyInfo pa = e.GetType().GetProperty("Account"), ps = e.GetType().GetProperty("Status");
                Account a = pa != null ? pa.GetValue(e, null) as Account : null;
                object s = ps != null ? ps.GetValue(e, null) : null;
                if (a == null || a.Name == null || s == null) return;
                lock (Mem) StatusText[a.Name] = s.ToString();
            }
            catch (Exception) { }
        }

        // ---------------------------------------------------------- files (accounts.txt whole via a temp file; accounts.log appended)
        // Never on NinjaTrader's thread: the page's connection thread or the 1 s timer. A failed save keeps what is in memory in
        // force, raises one alarm, and is tried again every second.
        private static void Save()
        {
            lock (FileLock)
            {
                SaveDetails();
                string text;
                lock (Mem)
                {
                    if (!loaded || readError != null || !dirty) return;   // a file that could not be read is never rewritten that run
                    StringBuilder b = new StringBuilder(Header).Append('\n');
                    foreach (Rec r in Recs.Values.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
                        b.Append(r.State).Append('\t').Append(r.ChangedMs.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(r.Name).Append('\n');
                    text = b.ToString();
                    dirty = false;
                }
                string err = null;
                try
                {
                    Directory.CreateDirectory(ChartBridgeConfig.Folder);
                    ChartBridgeFiles.WriteWhole(FilePath, text);   // 0.6.3 (audit C3): write-through, flushed, the previous copy kept as .bak
                }
                catch (Exception ex) { err = ex.Message; }
                bool alarm;
                lock (Mem)
                {
                    alarm = err != null && saveError == null;
                    if (err != null) dirty = true;
                    saveError = err;
                }
                if (alarm) Alarm("accounts.txt could not be saved (" + err + "): the checkmarks are in force now but may not survive a restart; ChartBridge tries again every second");
            }
        }

        // 0.5.1: accounts-detail.txt, whole via a temp file (under FileLock). A failed save is tried again every second; nothing
        // else depends on it this run (memory is in force).
        private static void SaveDetails()
        {
            string text;
            lock (Mem)
            {
                if (!loaded || readError != null || detailReadError || !detailDirty) return;   // a file that could not be read is never rewritten that run
                StringBuilder b = new StringBuilder(DetailHeader).Append('\n');
                foreach (KeyValuePair<string, double> kv in ConnectedAt.OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase))
                {
                    if (!Recs.ContainsKey(kv.Key)) continue;
                    string sid;
                    b.Append("connected\t").Append(((long)kv.Value).ToString(CultureInfo.InvariantCulture)).Append('\t').Append(kv.Key);
                    if (ConnectedSession.TryGetValue(kv.Key, out sid)) b.Append('\t').Append(sid);
                    b.Append('\n');
                }
                text = b.ToString();
                detailDirty = false;
            }
            try
            {
                Directory.CreateDirectory(ChartBridgeConfig.Folder);
                ChartBridgeFiles.WriteWhole(DetailPath, text);   // 0.6.3 (audit C3): write-through, flushed, the previous copy kept as .bak
            }
            catch (Exception ex)
            {
                bool first;
                lock (Mem) { first = !detailSaveFailed; detailSaveFailed = true; detailDirty = true; }
                if (first) ChartBridgeServer.Log("accounts-detail.txt could not be saved (" + ex.Message + "); trying again every second");
                return;
            }
            lock (Mem) detailSaveFailed = false;
        }

        // One Output line now, one accounts.log line when the log is next flushed (off NinjaTrader's thread).
        private static void NoteChange(string name, string what, string why)
        {
            ChartBridgeServer.Log("accounts: " + name + ": " + what + " (" + why + ")");
            string at = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", CultureInfo.InvariantCulture);
            lock (Mem) PendingLog.Add(new[] { at, name, what, why });
        }

        private static void FlushLog()
        {
            lock (FileLock)
            {
                List<string[]> lines;
                lock (Mem) { if (PendingLog.Count == 0) return; lines = PendingLog.ToList(); PendingLog.Clear(); }
                try
                {
                    Directory.CreateDirectory(ChartBridgeConfig.Folder);
                    File.AppendAllText(LogPath, string.Concat(lines.Select(l => string.Join("\t", l) + "\n")));
                }
                catch (Exception ex)
                {
                    ChartBridgeServer.Log("accounts.log could not be written (" + ex.Message + "); trying again");
                    lock (Mem) PendingLog.InsertRange(0, lines);
                }
            }
        }

        // ---------------------------------------------------------- telling the pages
        private static string Reject(string cid, string reason)
        {
            return "{\"type\":\"reject\"" + (cid != null ? ",\"cid\":" + CbJson.Str(cid) : "") + ",\"reason\":" + CbJson.Str(reason) + "}";
        }

        private static string Status(string level, string text) { return "{\"type\":\"status\",\"level\":\"" + level + "\",\"text\":" + CbJson.Str(text) + "}"; }

        private static void Alarm(string text)
        {
            ChartBridgeServer.Log("ALERT: " + text);
            ChartBridgeServer.SendToTraders(Status("error", text));
        }

        private static void Warn(string text)
        {
            ChartBridgeServer.Log("NOTE: " + text);
            ChartBridgeServer.SendToTraders(Status("warn", text));
        }

        private static void Info(string text)
        {
            ChartBridgeServer.Log("NOTE: " + text);
            ChartBridgeServer.SendToTraders(Status("info", text));
        }
    }

    // ---------------------------------------------------------------- None and the daily reset (DECISION 2026-10-14e)
    // Every branch (the order ticket, the bot, each agent, the copier's leader) may be on None, and None means nothing trades: a
    // new entry is refused with a plain reason; exits, flattens and the management of anything already open are never blocked.
    // The bot's and each agent's account files keep None as "account<TAB>-": a ChartBridge before 0.5.7 reads "-" as an account
    // name NinjaTrader does not have, so it refuses every entry too and nothing breaks. No account file is None (no longer Sim101).
    // The daily reset: once per day in the 17:00 to 18:00 ET break (New York time, daylight saving included), every branch
    // ChartBridge holds (the bot and the copier on or off) that is flat with no working order on its account goes to None; one with a position or a working order
    // is skipped and the pages get a note naming it. The day it ran is kept in daily-reset.txt, so a restart in the break does
    // not run it again (a branch chosen again after the reset stays). The order ticket's account is each page's own: the page
    // applies the same rule to it (live/live.js orderAccount, live/workspace.js).
    public static class ChartBridgeBranches
    {
        public const string None = "-";                 // the account files' None
        public static bool IsNone(string name) { return name == None; }
        // An account name as JSON, null for None.
        public static string Json(string name) { return IsNone(name) || name == null ? "null" : CbJson.Str(name); }

        // Test hook: the UTC clock (unused in NinjaTrader).
        public static Func<DateTime> ClockUtc;
        private static DateTime NowUtc() { Func<DateTime> f = ClockUtc; return f != null ? f() : DateTime.UtcNow; }
        private static readonly object Lk = new object();
        private static string doneDay;                  // the New York date the reset last ran (daily-reset.txt)
        private static bool loaded;
        private static readonly List<string> Skipped = new List<string>();   // the notes of the last run, for pages that sign in during its break
        private static string skippedDay;
        private static bool skippedLate;                // 0.6.3: the last run caught up a missed break
        private static string ResetFile { get { return Path.Combine(ChartBridgeConfig.Folder, "daily-reset.txt"); } }

        // 0.6.3 (review HIGH 1): the branches whose account was not known yet at the run (NinjaTrader does not list it, it is not
        // Connected, or not steady yet): tried again on every 2 s check for that day, kept in daily-reset.txt as pending lines.
        private static readonly HashSet<string> Pending = new HashSet<string>();
        private static readonly HashSet<string> PendingSaid = new HashSet<string>();
        private static string pendingMissed;

        // For the harness: forget the day (the file stays as it is).
        public static void Forget() { lock (Lk) { loaded = false; doneDay = null; Skipped.Clear(); skippedDay = null; skippedLate = false; Pending.Clear(); PendingSaid.Clear(); pendingMissed = null; } }

        // 0.6.3 (review HIGH 1): what a branch on this account would see is not known yet: null when known, else why. A position
        // there may simply not be shown yet, so the reset never counts such an account as idle.
        // review round 2 (MED B): the repo's own rule, ChartBridgeOrders.SteadyMs (30 s): while NinjaTrader reconnects, positions can
        // arrive after Connected, so a position that comes late is never read as idle
        public static double SettleMs = ChartBridgeOrders.SteadyMs;
        public static string UnknownWhy(Account a, string name)
        {
            if (a == null) return name + " is not in NinjaTrader yet";
            if (ChartBridgeAccounts.ConnectionText(a) != "connected") return name + " is not Connected";
            if (!ChartBridgeOrders.UpFor(a, SettleMs)) return name + " has only just connected";
            return null;
        }
        // 0.6.3 (review round 2, MED A): Anthony chose this branch's account on the page (an account, a group, a league seat or None):
        // his choice always wins over a pending reset, so the branch leaves Pending and daily-reset.txt is written again.
        public static bool Chosen(string key)
        {
            string day;
            List<string> keep;
            lock (Lk) { if (!Pending.Remove(key)) return false; day = doneDay; keep = Pending.ToList(); }
            if (day != null) WriteDay(day, keep);
            ChartBridgeServer.Log("daily reset: " + key + "'s account was chosen on the page: its pending reset is dropped (the choice stands)");
            return true;
        }
        public static bool IsPending(string key) { lock (Lk) return Pending.Contains(key); }
        // Review round 2 (LOW C): while a branch's reset is pending it takes no new entries (the 17:00 rule, enforced in the short
        // window after a reconnect); exits, legs and flattens are never affected. The status words, or null.
        public static string WaitingWords(string key, string branch, string account)
        {
            if (!IsPending(key)) return null;
            return "waiting for the daily reset: " + account + " was " + branch + "'s account before the 17:00 ET reset and is not known yet (not in NinjaTrader, not Connected, or Connected under 30 s); no new entries until its reset has run or an account is chosen on the page (exits always work)";
        }
        // A retry of pending branches is running on this thread: a branch no longer pending (chosen on the page meanwhile) is left
        // alone. Asked by each branch's reset under the same lock its page choice takes (the agent's and the bot's PlaceGate).
        [ThreadStatic] private static bool retrying;
        public static bool DroppedWhileRetrying(string key) { return retrying && !IsPending(key); }

        // The words a branch returns for that: "?" first, so Run keeps it pending.
        public static string WaitWords(string branch, string account, string why) { return "?" + branch + " stays on " + account + " for now: " + why + ", so its positions and orders are not known; its reset runs once they are"; }

        // A branch on this account is flat with no working order: no position (any contract) and no order that may still fill.
        public static bool Idle(Account a)
        {
            if (a == null) return true;   // not listed by NinjaTrader: nothing of it can be seen working (a branch on it trades nothing)
            lock (a.Positions) if (a.Positions.Any(p => p.MarketPosition != MarketPosition.Flat && p.Quantity != 0)) return false;
            lock (a.Orders) if (a.Orders.Any(o => ChartBridgeOrders.AgentMayFillState(o.OrderState))) return false;
            return true;
        }

        // ---------------------------------------------------------- prop accounts (Anthony's rulings: agents trade the prop accounts)
        // Anthony picks his personal account once on the chart page's Accounts tab (the accountPersonal message; 2026-11-11: "make
        // it a one-time pick on the chart page", nothing typed into a file by hand). ChartBridge keeps it in personal-account.txt
        // next to config.txt. With it, an account is prop when it is not that account, not Sim and not Backtest or Playback. With
        // no pick, nothing is prop and ChartBridge behaves as before. A NEW notion: the accounts' "kind" (prop = in a group,
        // personal = in no group) keeps its own meaning. The name is never written to the Output window or a log; the page that
        // made the pick sees it marked on its own row (the accounts message's personal).
        private static volatile string personal;
        private static volatile bool personalUnread;
        // 0.6.27 (review 2 item 1): for /diag copyGate only (counted, never said): the pick, and whether personal-account.txt exists
        // but names nothing readable (set at LoadPersonal).
        internal static string PersonalPick { get { return personal; } }
        internal static bool PersonalUnread { get { return personalUnread; } }
        private static string PersonalFile { get { return Path.Combine(ChartBridgeConfig.Folder, "personal-account.txt"); } }
        // At start (ChartBridgeAccounts.StartNow, before the agents start) and in the harness.
        public static void LoadPersonal()
        {
            string p = ChartBridgeFiles.PersonalAccount(PersonalFile);
            personal = p != null && !IsNone(p) ? p : null;
            bool there = false;
            try { there = File.Exists(PersonalFile); } catch (Exception) { there = true; }
            personalUnread = p == null && there;   // 0.6.27 (review 2 item 1): a file that names nothing readable: the pick is not known
            ChartBridgeServer.Log(personal != null ? "the personal account is picked (personal-account.txt): every other account that is not Sim, Backtest or Playback is prop"
                                  : ChartBridgeLegion.BotsOnly ? "no personal account is picked on this bots-only PC: its prop accounts are The Desk's eval and funded accounts (its account ledger, read once a minute)"
                                  : "no personal account is picked (the chart page's Accounts tab): no account is prop");
        }
        public static bool IsPersonal(string name) { string p = personal; return p != null && name != null && string.Equals(name, p, StringComparison.OrdinalIgnoreCase); }
        // The page's accountPersonal: {account: "<name>"} picks it, {clear: true} takes the pick away. Refused while any agent is in
        // Auto (what is prop would change under it: every agent to Shadow or Copilot first); the account must be one NinjaTrader
        // lists now, never Sim, Backtest or Playback. Every agent's saved Auto goes with a change (it was saved under the old
        // pick). Null when done, else why not.
        public static string SetPersonal(string name, bool clear)
        {
            if (clear == (name != null)) return "accountPersonal takes account (a plain string) or clear true, one of them";
            List<string> auto = ChartBridgeAgents.InAuto();
            if (auto.Count > 0) return "agent " + string.Join(", ", auto) + (auto.Count == 1 ? " is" : " are") + " in Auto: set every agent to Shadow first, then change the personal account";
            if (!clear)
            {
                if (IsNone(name) || ChartBridgeOrders.IsNeverTradable(name)) return name + " cannot be the personal account (Backtest and Playback never are)";
                List<Account> same;
                lock (Account.All) same = Account.All.Where(x => x.Name != null && x.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
                if (same.Count == 0) return name + " is not in NinjaTrader now: pick the personal account while it is listed";
                if (same.Any(x => ChartBridgeBot.IsSim(x) || ChartBridgeAccounts.IsSim(x))) return name + " is a Sim account: the personal account is a live account";
                name = same[0].Name;
                string err = ChartBridgeFiles.SavePersonalAccount(PersonalFile, name);
                if (err != null) return "personal-account.txt could not be saved (" + err + "); nothing changed";
            }
            else
            {
                string err = ChartBridgeFiles.ClearKill(PersonalFile);
                if (err != null) return "personal-account.txt could not be removed (" + err + "); nothing changed";
            }
            personal = clear ? null : name;
            ChartBridgeAgents.PersonalChanged();
            ChartBridgeServer.Log(clear ? "the personal account's pick was taken away on the page: no account is prop" : "the personal account was picked on the page: every other account that is not Sim, Backtest or Playback is prop");
            return null;
        }
        public static bool PersonalNamed { get { return personal != null; } }
        // 0.8.1 (Anthony 2026-12-09: "I would almost never pull the charting page up on HOMESERVER, as we dont trade from there, so
        // new eval accounts or evals that promote to funded should be automatically accepted there"): a bots-only PC
        // (ChartBridgeLegion.BotsOnly) with no personal account picked takes its prop accounts from The Desk's account ledger: an
        // account The Desk types eval or funded (ChartBridgeGroups.InLedger, read once a minute with the lane rule) is prop, with
        // the same NinjaTrader tests as below. A personal pick, when one is made there, decides as on every other PC.
        public static bool LedgerDecides { get { return personal == null && ChartBridgeLegion.BotsOnly; } }
        // Whether prop can be told now: a personal account is picked, or the ledger decides and has been read.
        public static bool PropKnown { get { return personal != null || (LedgerDecides && ChartBridgeGroups.LedgerKnown); } }
        // Prop: a personal account is named (or, on a bots-only PC with none, The Desk's ledger types it eval or funded), and this account is not it, not Backtest or Playback (ChartBridgeOrders.IsNeverTradable),
        // and NinjaTrader lists it and does not call it Sim by either existing test (ChartBridgeBot.IsSim, ChartBridgeAccounts.IsSim).
        // An account NinjaTrader does not list is not prop (its Sim cannot be read: the careful side).
        public static bool IsProp(string name)
        {
            string p = personal;
            if (string.IsNullOrEmpty(name) || IsNone(name)) return false;
            if (p == null) { if (!ChartBridgeLegion.BotsOnly || !ChartBridgeGroups.InLedger(name)) return false; }   // 0.8.1: the ledger decides
            else if (string.Equals(name, p, StringComparison.OrdinalIgnoreCase)) return false;
            if (ChartBridgeOrders.IsNeverTradable(name)) return false;
            List<Account> same;
            lock (Account.All) same = Account.All.Where(a => a.Name != null && a.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).ToList();
            if (same.Count == 0) return false;
            return same.All(a => !ChartBridgeBot.IsSim(a) && !ChartBridgeAccounts.IsSim(a));
        }

        // THE ONE PLACE for an exception to the reset: true keeps that branch's account (and its mode) through the reset. Only an
        // agent (agent:<id>) whose every seat is prop and whose saved Auto intent (agent-<id>-auto.txt) names this account. Decided
        // from the file, never the live mode: the caught-up reset at start runs while every agent is still in Shadow. The bot and
        // the copier: never. An agent in Shadow or Copilot (no intent saved) goes to None as before.
        public static bool KeepThroughReset(string branch, string account)
        {
            if (LaneGroupKept(branch, account)) return true;   // 0.6.22: a lane trader keeps its lane group (A3)
            if (!PropKnown || branch == null || !branch.StartsWith("agent:", StringComparison.Ordinal)) return false;   // 0.8.1: or the ledger decides
            ChartBridgeAgent ag = ChartBridgeAgents.Get(branch.Substring(6));
            if (ag == null) return false;
            List<string> seats = ag.SeatsForProp();
            return seats.Count > 0 && seats.All(x => IsProp(x)) && ag.SavedAutoOn(account);
        }

        // 0.6.22 (A3, the coordinator's answers of 2026-11-13 and Anthony's standing rule: the lanes run themselves): an agent on a
        // group whose Type is eval or funded (a lane of Legion) keeps that group through the 17:00 reset, so nobody gives it back by
        // hand each day. Auto still ends at 17:00 for every agent (EndAutoAtReset runs first), so the lane is disarmed until Anthony
        // arms it. Any other group, an account, the bot and the copier are reset as before. account is the branch's key ("group:<id>").
        public static bool LaneGroupKept(string branch, string account)
        {
            if (branch == null || !branch.StartsWith("agent:", StringComparison.Ordinal)) return false;
            if (account == null || !account.StartsWith("group:", StringComparison.Ordinal)) return false;
            string t = ChartBridgeGroups.TypeOf(account.Substring(6));
            return t == "eval" || t == "funded";
        }

        // Every 2 s (ChartBridge's poll timer) and once at start: the reset once per day, in the break. 0.6.3 (audit C1): when the
        // last reset saved in daily-reset.txt is older than the latest 17:00 ET at or before now (the page's resetDay rule), that
        // break was missed (ChartBridge or the PC was off) and the reset runs now, with the same Idle and skip rules. No
        // daily-reset.txt (or one that does not read) is not a missed break: it runs in the next break, as before. A day ahead
        // of now (the clock moved back) is not due.
        public static void Poll() { if (!HarnessManual) Check(); }
        public static bool HarnessManual;               // test hook: the harness calls Check itself (its clock is a stand-in)
        public static void Check()
        {
            DateTime et = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(NowUtc(), DateTimeKind.Utc), ChartBridgeTime.Eastern);
            bool inBreak = et.Hour == 17;
            if (inBreak) { try { ChartBridgeGroups.EodMark(); } catch (Exception ex) { ChartBridgeServer.Log("groups: end-of-day highs error: " + ex.Message); } }   // 0.5.8: every 2 s in the break (the day's close)
            string day = DueDay(et);
            string missed;
            HashSet<string> retry = null;
            lock (Lk)
            {
                if (!loaded) { List<string> pend; string miss; doneDay = ReadDay(out pend, out miss); loaded = true; Pending.Clear(); if (doneDay != null) { foreach (string k in pend) Pending.Add(k); pendingMissed = miss; } }
                if (doneDay == day && Pending.Count > 0) retry = new HashSet<string>(Pending);
            }
            if (retry != null) { Run(day, pendingMissed, retry); return; }
            lock (Lk)
            {
                if (doneDay == day) return;
                if (!inBreak && (doneDay == null || string.CompareOrdinal(doneDay, day) > 0)) return;
                missed = inBreak ? null : day;
                doneDay = day;
                Pending.Clear(); PendingSaid.Clear(); pendingMissed = missed;
            }
            WriteDay(day, null);
            Run(day, missed, null);
        }

        // The New York date of the latest 17:00 ET at or before this New York time (live/live.js resetDay).
        public static string DueDay(DateTime et)
        {
            DateTime d = et.Hour >= 17 ? et.Date : et.Date.AddDays(-1);
            return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        private static string ReadDay(out List<string> pending, out string missed)
        {
            pending = new List<string>();
            missed = null;
            try
            {
                string[] lines = File.Exists(ResetFile) ? File.ReadAllLines(ResetFile) : null;
                string d = DayIn(lines);
                if (d == null)
                {
                    // 0.6.3 (audit C3, review MED 5): no day line (a power cut), or no file left by a replace that was cut off: the
                    // last good copy (.bak), or the temp file that was about to replace it
                    foreach (string alt in new[] { ChartBridgeFiles.BackupOf(ResetFile), ResetFile + ".tmp" })
                    {
                        string[] al = ChartBridgeFiles.ReadAny(alt);
                        string ad = DayIn(al);
                        if (ad == null) continue;
                        ChartBridgeServer.Log("daily-reset.txt " + (lines == null ? "is missing" : "names no day") + ": " + Path.GetFileName(alt) + " is used (" + ad + ")");
                        lines = al; d = ad; break;
                    }
                }
                if (d != null) foreach (string raw in lines) { string[] p = raw.Trim().Split('\t'); if (p.Length == 2 && p[0] == "pending" && p[1].Length > 0) pending.Add(p[1]); if (p.Length == 2 && p[0] == "missed" && System.Text.RegularExpressions.Regex.IsMatch(p[1], "^[0-9]{4}-[0-9]{2}-[0-9]{2}$")) missed = p[1]; }   // review round 2 (LOW D): a caught-up run
                return d;
            }
            catch (Exception ex) { ChartBridgeServer.Log("daily-reset.txt could not be read (" + ex.Message + "): the reset runs in this break"); }
            return null;
        }

        private static string DayIn(string[] lines)
        {
            if (lines == null) return null;
            foreach (string raw in lines)
            {
                string[] p = raw.Trim().Split('\t');
                if (p.Length == 2 && p[0] == "day" && System.Text.RegularExpressions.Regex.IsMatch(p[1], "^[0-9]{4}-[0-9]{2}-[0-9]{2}$")) return p[1];
            }
            return null;
        }

        // pending (0.6.3): the branches still to reset that day, "pending<TAB><key>" lines (a ChartBridge before 0.6.3 reads only the
        // day line).
        private static void WriteDay(string day, IEnumerable<string> pending)
        {
            try
            {
                Directory.CreateDirectory(ChartBridgeConfig.Folder);
                List<string> lines = new List<string> { "# ChartBridge daily reset (written by ChartBridge; do not edit)", "# the New York date the 17:00 ET reset to None last ran (pending: a branch whose account was not known yet)", "day\t" + day };
                if (pending != null) foreach (string k in pending.OrderBy(x => x, StringComparer.Ordinal)) lines.Add("pending\t" + k);
                string miss;
                lock (Lk) miss = pendingMissed;
                if (pending != null && pending.Any() && miss != null) lines.Add("missed\t" + miss);   // review round 2 (LOW D): a retry after a restart still says caught up
                ChartBridgeFiles.WriteLines(ResetFile, lines);   // 0.6.3 (audit C3): write-through, flushed, the previous copy kept as .bak
            }
            catch (Exception ex) { ChartBridgeServer.Log("daily-reset.txt could not be saved (" + ex.Message + "); a restart in this break would run the reset again"); }
        }

        // Each branch: "" when it went to None (or was None), "?..." when its account is not known yet (kept pending and tried
        // again), else why it was skipped. only: the pending branches to try again (null: every branch).
        private static void Run(string day, string missed, HashSet<string> only)
        {
            List<string> done = new List<string>(), skipped = new List<string>(), waits = new List<string>();
            HashSet<string> pend = new HashSet<string>();
            Action<string, string, Func<string>> one = (key, branch, reset) =>
            {
                if (only != null && !only.Contains(key)) return;
                string why;
                retrying = only != null;
                try { why = reset(); } finally { retrying = false; }
                if (why == null) return;
                if (why.Length == 0) done.Add(branch);
                else if (why[0] == '?') { pend.Add(key); bool say; lock (Lk) say = PendingSaid.Add(key); if (say) waits.Add(why.Substring(1)); }
                else skipped.Add(why);
            };
            // on or off (the coordinator's ruling 2026-10-14: a branch that is off would come back on with yesterday's account)
            one("bot", "the bot", ChartBridgeBot.ResetToNone);
            foreach (ChartBridgeAgent a in ChartBridgeAgents.All()) { ChartBridgeAgent x = a; one("agent:" + x.Id, "agent " + x.Id, x.ResetToNone); }
            one("copier", "the copier's leader", ChartBridgeCopier.ResetToNone);
            bool changed;
            lock (Lk)
            {
                HashSet<string> before = new HashSet<string>(Pending);
                if (only != null) Pending.RemoveWhere(k => only.Contains(k) && !pend.Contains(k));
                foreach (string k in pend) Pending.Add(k);
                changed = !before.SetEquals(Pending);
            }
            if (changed || (only == null && pend.Count > 0)) { List<string> keep; lock (Lk) keep = Pending.ToList(); WriteDay(day, keep); }
            string head = missed == null ? "Daily reset (17:00 ET): " : "Daily reset (17:00 ET, caught up now: ChartBridge was not running at 17:00 ET on " + missed + "): ";
            foreach (string w in waits) { ChartBridgeServer.Log(head + w); ChartBridgeServer.SendToTraders(StatusJson("warn", head + w)); }
            if (only != null && done.Count == 0 && skipped.Count == 0) return;
            if (done.Count > 0)
            {
                string names = done.Count == 1 ? done[0] : string.Join(", ", done.Take(done.Count - 1)) + " and " + done[done.Count - 1];
                string text = head + names + (done.Count == 1 ? " is" : " are") + " on None now: nothing trades until an account is chosen";
                ChartBridgeServer.Log(text);
                ChartBridgeServer.SendToTraders(StatusJson("info", text));
            }
            lock (Lk) { if (only == null) Skipped.Clear(); skippedDay = day; skippedLate = missed != null; foreach (string w in skipped) Skipped.Add(head + w); }
            foreach (string w in skipped) { ChartBridgeServer.Log(head + w); ChartBridgeServer.SendToTraders(StatusJson("warn", head + w)); }
        }

        // A page that signs in during the same break gets the skipped notes too (a reset caught up late: until the next 17:00).
        public static void SignedIn(ChartBridgeClient c)
        {
            DateTime et = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(NowUtc(), DateTimeKind.Utc), ChartBridgeTime.Eastern);
            List<string> notes;
            lock (Lk) notes = (et.Hour == 17 || skippedLate) && skippedDay == DueDay(et) ? Skipped.ToList() : new List<string>();
            foreach (string n in notes) c.Send(StatusJson("warn", n));
        }

        // "skipped" words for a branch that keeps its account.
        public static string SkipWords(string branch, string account) { return branch + " stays on " + account + ": it has a position or a working order there (it goes to None at a later reset once flat, or choose None yourself)"; }

        private static string StatusJson(string level, string text) { return "{\"type\":\"status\",\"level\":\"" + level + "\",\"text\":" + CbJson.Str(text) + "}"; }
    }
}
