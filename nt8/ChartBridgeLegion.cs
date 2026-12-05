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
//     changed or 5 s passed since the last one (the heartbeat, so Legion can tell a quiet PC from a dead one);
//   - the PC's name is the one every Desk message carries (config.txt's pc, else the computer name);
//   - off unless config.txt names legion (http://<server>:8861). The token is the one line of the file legionTokenFile names; it goes
//     only in the X-Legion-Token header and is never logged, shown on /diag or put in a message. A refused token is asked again only
//     after 30 s, with the file read again (so a fixed file needs no restart).
// Nothing Legion answers is acted on in 0.8.0: the answer is read and dropped.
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
        public const int HeartbeatMs = 5000, RefusedWaitMs = 30000, MaxBody = 4 * 1024 * 1024, MaxFills = 1000;
        public const double FillsKeepMs = 24 * 3600 * 1000.0, QuoteAgeMs = 60000;
        public static readonly string[] QuoteRoots = { "NQ", "MNQ" };
        public static int TimeoutMs = 3000;
        public static Func<double> NowMs = ChartBridgeTime.NowUtcMs;

        // ---------------------------------------------------------- config.txt: legion, legionTokenFile
        public static string Url = "", TokenFile = "";
        public static void ResetConfig() { Url = ""; TokenFile = ""; }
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
            return false;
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
        private static readonly List<KeyValuePair<double, string>> Fills = new List<KeyValuePair<double, string>>();   // its time (UTC ms), the exec message
        public static void OnExec(string execJson)
        {
            if (!On || string.IsNullOrEmpty(execJson)) return;
            double u = NowMs();
            System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(execJson, "\"u\":([0-9.]+)");
            if (m.Success) double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out u);
            lock (Fills) { Fills.Add(new KeyValuePair<double, string>(u, execJson)); if (Fills.Count > MaxFills) Fills.RemoveRange(0, Fills.Count - MaxFills); }
        }
        public static string FillsJson(double now)
        {
            lock (Fills)
            {
                Fills.RemoveAll(f => now - f.Key > FillsKeepMs);
                return "[" + string.Join(",", Fills.OrderBy(f => f.Key).Select(f => f.Value)) + "]";
            }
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

        public static void Clear()
        {
            lock (Fills) Fills.Clear();
            lock (Sync) { lastCore = null; token = null; lastSentMs = double.NegativeInfinity; lastOkMs = double.NaN; refusedAtMs = double.NegativeInfinity; state = "off"; why = "config.txt names no legion"; sent = 0; failed = 0; }
        }

        // The body Legion reads: format legion.pc/1. "at" is left out of the change check, so a quiet PC sends only its heartbeat.
        public static string Core(string accounts, string groups, IEnumerable<string> agents, string bot) { return Core(accounts, groups, agents, bot, "[]", "{}"); }
        public static string Core(string accounts, string groups, IEnumerable<string> agents, string bot, string fills, string quotes)
        {
            StringBuilder b = new StringBuilder("\"format\":\"legion.pc/1\"");
            b.Append(",\"pc\":").Append(CbJson.Str(ChartBridgeBars.PcName()))
             .Append(",\"version\":").Append(CbJson.Str(ChartBridgeServer.Version))
             .Append(",\"accounts\":").Append(string.IsNullOrEmpty(accounts) ? "null" : accounts)
             .Append(",\"groups\":").Append(string.IsNullOrEmpty(groups) ? "null" : groups)
             .Append(",\"agents\":[").Append(string.Join(",", agents.Where(a => !string.IsNullOrEmpty(a)))).Append(']')
             .Append(",\"bot\":").Append(string.IsNullOrEmpty(bot) ? "null" : bot)
             .Append(",\"fills\":").Append(string.IsNullOrEmpty(fills) ? "[]" : fills)
             .Append(",\"quotes\":").Append(string.IsNullOrEmpty(quotes) ? "{}" : quotes);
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
            string fills = "[]", quotes = "{}";
            try { fills = FillsJson(NowMs()); } catch (Exception) { fills = "[]"; }
            try { quotes = QuotesJson(); } catch (Exception) { quotes = "{}"; }
            MaybeSend(Core(accounts, groups, agents, bot, fills, quotes));
        }

        private static void Note(string text) { lock (Sync) why = text; }

        // Sends the core when it changed or the heartbeat is due, one send at a time (a slow Legion never stacks sends up).
        public static bool MaybeSend(string core)
        {
            double now = NowMs();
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

        private static string Token()
        {
            lock (Sync) if (token != null) return token;
            string t = "";
            try { if (TokenFile.Length > 0 && File.Exists(TokenFile)) t = (File.ReadAllLines(TokenFile).FirstOrDefault() ?? "").Trim(); } catch (Exception) { t = ""; }
            lock (Sync) token = t;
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
                using (HttpWebResponse res = (HttpWebResponse)await call)
                using (StreamReader r = new StreamReader(res.GetResponseStream(), Encoding.UTF8)) r.ReadToEnd();   // 0.8.0: read and dropped
                bool back;
                lock (Sync) { back = state != "sent"; state = "sent"; why = null; lastOkMs = NowMs(); sent++; }
                if (back) ChartBridgeServer.Log("Legion is taking this PC's feed.");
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
                       ",\"sent\":" + sent.ToString(CultureInfo.InvariantCulture) + ",\"failed\":" + failed.ToString(CultureInfo.InvariantCulture) + "}";
        }
    }
}
