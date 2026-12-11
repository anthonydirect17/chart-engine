// 0.8.0 (the reset build, Anthony 2026-12-05): the feed to Legion (nt8/ChartBridgeLegion.cs): off unless config.txt names legion; one
// POST to a Legion of its own on 127.0.0.1 with the token from legionTokenFile in X-Legion-Token; a change sent at once, the same state
// only as the 5 s heartbeat; a refused token waits 30 s and the file is read again; no token file sends nothing; a Legion that is
// down or slow is said once; /diag never carries the token. Made-up names and a made-up token only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static class LegionHarness
{
    static double clock = 1796000000000;   // a made-up time (UTC ms)
    static readonly object Got = new object();
    static readonly List<string[]> Posts = new List<string[]>();   // path, token header, body
    static int answer = 200, delayMs = 0;
    static string answerBody = null;

    static int Count() { lock (Got) return Posts.Count; }
    static string[] Last() { lock (Got) return Posts.Count > 0 ? Posts[Posts.Count - 1] : null; }
    static bool WaitFor(Func<bool> ok, int ms) { DateTime end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { if (ok()) return true; Thread.Sleep(20); } return ok(); }
    static bool Idle() { return WaitFor(() => typeof(ChartBridgeLegion).GetField("sending", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null).Equals(0), 5000); }

    public static void Run(Action<bool, string> check)
    {
        Func<double> nowWas = ChartBridgeLegion.NowMs;
        int timeoutWas = ChartBridgeLegion.TimeoutMs;
        int port = 20000 + new Random().Next(9000);
        string tokenFile = Path.Combine(Path.GetTempPath(), "legion-harness-token-" + port + ".txt");
        HttpListener legion = new HttpListener();
        legion.Prefixes.Add("http://127.0.0.1:" + port + "/");
        legion.Start();
        Thread serve = new Thread(() =>
        {
            while (legion.IsListening)
            {
                HttpListenerContext ctx;
                try { ctx = legion.GetContext(); } catch (Exception) { return; }
                string body;
                using (StreamReader r = new StreamReader(ctx.Request.InputStream, Encoding.UTF8)) body = r.ReadToEnd();
                lock (Got) Posts.Add(new[] { ctx.Request.Url.AbsolutePath, ctx.Request.Headers["X-Legion-Token"] ?? "", body });
                if (delayMs > 0) Thread.Sleep(delayMs);
                try
                {
                    ctx.Response.StatusCode = answer;
                    byte[] b = Encoding.UTF8.GetBytes(answerBody ?? "{\"ok\":" + (answer == 200 ? "true" : "false") + "}");
                    ctx.Response.OutputStream.Write(b, 0, b.Length);
                    ctx.Response.Close();
                }
                catch (Exception) { }
            }
        });
        serve.IsBackground = true;
        serve.Start();
        try
        {
            ChartBridgeLegion.NowMs = () => clock;
            ChartBridgeLegion.TimeoutMs = 1000;

            // off: no legion line, "off", or a line that is not a web address
            ChartBridgeLegion.ResetConfig(); ChartBridgeLegion.Clear();
            check(!ChartBridgeLegion.On, "legion: off with no legion line");
            ChartBridgeLegion.Tick(new List<Account>(), clock);
            check(Count() == 0 && ChartBridgeLegion.DiagJson().Contains("\"state\":\"off\""), "legion: off sends nothing and /diag says off");
            check(ChartBridgeLegion.ReadConfig("legion", "off") && !ChartBridgeLegion.On, "legion: legion = off is off");
            check(ChartBridgeLegion.ReadConfig("legion", "ftp://127.0.0.1:" + port) && !ChartBridgeLegion.On, "legion: an address that is not http or https leaves it off");
            check(!ChartBridgeLegion.ReadConfig("deskUrl", "http://127.0.0.1:1"), "legion: another key is not taken");

            // on, but no token file (0.8.2): the page's panel only; nothing is sent and nothing counts as a failed send
            check(ChartBridgeLegion.ReadConfig("legion", "http://127.0.0.1:" + port + "/") && ChartBridgeLegion.On && ChartBridgeLegion.Url == "http://127.0.0.1:" + port, "legion: on, the trailing slash dropped");
            check(!ChartBridgeLegion.MaybeSend("\"format\":\"legion.pc/1\",\"pc\":\"TESTPC\""), "legion: no legionTokenFile: not sent");
            check(!ChartBridgeLegion.MaybeSend("\"format\":\"legion.pc/1\",\"pc\":\"TESTPC\",\"n\":2"), "legion: no legionTokenFile: a change is not sent either");
            Idle();
            check(Count() == 0 && ChartBridgeLegion.DiagJson().Contains("\"state\":\"panel only\"") && ChartBridgeLegion.DiagJson().Contains("legionTokenFile") && ChartBridgeLegion.DiagJson().Contains("\"failed\":0"), "legion: no legionTokenFile: panel only, nothing sent, no failed send counted");

            // the token: the first line of the file, in the header only
            File.WriteAllText(tokenFile, "made-up-token-1\nsecond line ignored\n");
            check(ChartBridgeLegion.ReadConfig("legionTokenFile", tokenFile), "legion: legionTokenFile taken");
            ChartBridgeLegion.Clear();
            string core = "\"format\":\"legion.pc/1\",\"pc\":\"TESTPC\",\"n\":1";
            check(ChartBridgeLegion.MaybeSend(core), "legion: the first state is sent");
            check(WaitFor(() => Count() == 1, 3000) && Idle(), "legion: Legion got one post");
            string[] p = Last();
            check(p != null && p[0] == "/api/pc/feed" && p[1] == "made-up-token-1", "legion: POST /api/pc/feed with the file's first line as X-Legion-Token");
            check(p != null && p[2].StartsWith("{" + core + ",\"at\":1796000000000}"), "legion: the body is the core and its time");
            check(ChartBridgeLegion.DiagJson().Contains("\"state\":\"sent\"") && !ChartBridgeLegion.DiagJson().Contains("made-up-token"), "legion: /diag says sent and never carries the token");

            // the same state: only the heartbeat; a change: at once
            clock += 500;
            check(!ChartBridgeLegion.MaybeSend(core), "legion: the same state half a second later is not sent");
            clock += 500;
            check(ChartBridgeLegion.MaybeSend(core) && WaitFor(() => Count() == 2, 3000) && Idle(), "legion: the same state 1 s after the last send is the heartbeat");
            clock += 1000;
            check(ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":2")) && WaitFor(() => Count() == 3, 3000) && Idle(), "legion: a changed state 1 s later is sent at once");

            // a refused token: said once, nothing for 30 s, then the file read again
            answer = 401;
            clock += 1000;
            ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":3"));
            check(WaitFor(() => Count() == 4, 3000) && Idle() && ChartBridgeLegion.DiagJson().Contains("\"state\":\"refused\""), "legion: a 401 is refused");
            answer = 200;
            File.WriteAllText(tokenFile, "made-up-token-2\n");
            clock += 10000;
            check(!ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":4")) && Count() == 4, "legion: nothing sent within 30 s of a refusal");
            clock += 21000;
            check(ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":5")) && WaitFor(() => Count() == 5, 3000) && Idle(), "legion: asked again after 30 s");
            p = Last();
            check(p != null && p[1] == "made-up-token-2" && ChartBridgeLegion.DiagJson().Contains("\"state\":\"sent\""), "legion: the token file read again, sent");

            // 0.8.1: a token file put in place after the start (missing, then empty, then written) works with no F5 and no Clear
            string lateFile = tokenFile + ".late";
            try { File.Delete(lateFile); } catch (Exception) { }
            check(ChartBridgeLegion.ReadConfig("legionTokenFile", lateFile), "legion (0.8.1): legionTokenFile names a file that is not there yet");
            ChartBridgeLegion.Clear();
            int lateBefore = Count();
            clock += 1000;
            ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":51"));
            Idle();
            check(Count() == lateBefore && ChartBridgeLegion.DiagJson().Contains("legionTokenFile is missing or empty"), "legion (0.8.1): the file missing: nothing sent, refused with why");
            File.WriteAllText(lateFile, "\n");
            clock += 1000;
            ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":52"));
            Idle();
            check(Count() == lateBefore && ChartBridgeLegion.DiagJson().Contains("legionTokenFile is missing or empty"), "legion (0.8.1): the file empty: still nothing sent");
            File.WriteAllText(lateFile, "made-up-token-late\n");
            clock += 1000;
            check(ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":53")) && WaitFor(() => Count() == lateBefore + 1, 3000) && Idle(), "legion (0.8.1): the file written: the next try reads it and sends (no F5)");
            p = Last();
            check(p != null && p[1] == "made-up-token-late" && ChartBridgeLegion.DiagJson().Contains("\"state\":\"sent\"") && !ChartBridgeLegion.DiagJson().Contains("made-up-token-late"),
                  "legion (0.8.1): the late file's token in the header only; /diag says sent and never carries it");
            bool logged; lock (NinjaTrader.Code.Output.Lines) logged = NinjaTrader.Code.Output.Lines.Any(l => l.Contains("made-up-token-late"));
            check(!logged, "legion (0.8.1): the token never reaches the Output window");
            check(ChartBridgeLegion.ReadConfig("legionTokenFile", tokenFile), "legion: back to the first token file");
            try { File.Delete(lateFile); } catch (Exception) { }

            // a slow Legion: down, said with why; the next change is sent again (nothing is lost but a moment)
            delayMs = 2500;
            clock += 1000;
            ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":6"));
            check(Idle() && ChartBridgeLegion.DiagJson().Contains("\"state\":\"down\"") && ChartBridgeLegion.DiagJson().Contains("did not answer"), "legion: a Legion slower than the time limit is down, with why");
            delayMs = 0;
            Thread.Sleep(2600);
            int before = Count();
            clock += 1000;
            check(ChartBridgeLegion.MaybeSend(core.Replace("\"n\":1", "\"n\":6")) && WaitFor(() => Count() == before + 1, 3000) && Idle(), "legion: after a failure the same state is sent again (a failure forgets what was sent)");

            // the timer's own build: the pages' messages from an empty account list, every part named
            clock += 6000;
            ChartBridgeLegion.Tick(new List<Account>(), clock);
            check(WaitFor(() => Count() == before + 2, 3000) && Idle(), "legion: the timer's build is sent");
            p = Last();
            check(p != null && p[2].Contains("\"fills\":[") && p[2].Contains("\"quotes\":{\"NQ\":"), "legion: the body carries the fills and the NQ and MNQ prices");
            check(p != null && p[2].Contains("\"format\":\"legion.pc/1\"") && p[2].Contains("\"accounts\":{\"type\":\"accounts\"") && p[2].Contains("\"agents\":[") && p[2].Contains("\"bot\":") && p[2].Contains("\"version\":\"" + ChartBridgeServer.Version + "\""), "legion: the body carries accounts, groups, agents, bot and the version");

            // the fills: kept as the pages got them, 24 hours, at most MaxFills, oldest first
            ChartBridgeLegion.OnExec("{\"type\":\"exec\",\"account\":\"SIM-L\",\"root\":\"MNQ\",\"side\":\"buy\",\"qty\":1,\"p\":25000,\"u\":" + (clock - 1000).ToString("0") + "}");
            ChartBridgeLegion.OnExec("{\"type\":\"exec\",\"account\":\"SIM-L\",\"root\":\"MNQ\",\"side\":\"sell\",\"qty\":1,\"p\":25010,\"u\":" + (clock - 500).ToString("0") + "}");
            ChartBridgeLegion.OnExec("{\"type\":\"exec\",\"account\":\"SIM-L\",\"root\":\"MNQ\",\"side\":\"buy\",\"qty\":1,\"p\":24000,\"u\":" + (clock - 25 * 3600000.0).ToString("0") + "}");
            string fl = ChartBridgeLegion.FillsJson(clock);
            check(fl.Contains("25000") && fl.Contains("25010") && !fl.Contains("24000") && fl.IndexOf("25000") < fl.IndexOf("25010"), "legion: the fills of the last 24 hours, oldest first: " + fl);
            for (int i = 0; i < ChartBridgeLegion.MaxFills + 5; i++) ChartBridgeLegion.OnExec("{\"u\":" + clock.ToString("0") + ",\"n\":" + i + "}");
            fl = ChartBridgeLegion.FillsJson(clock);
            check(fl.Split(new[] { "\"n\":" }, StringSplitOptions.None).Length - 1 == ChartBridgeLegion.MaxFills && !fl.Contains("25000"), "legion: at most MaxFills, the newest kept");
            double nqLast, mnqLast;
            bool nqFresh = ChartBridgeOrders.AgentFreshLast("NQ", ChartBridgeLegion.QuoteAgeMs, out nqLast), mnqFresh = ChartBridgeOrders.AgentFreshLast("MNQ", ChartBridgeLegion.QuoteAgeMs, out mnqLast);
            string want = "{\"NQ\":" + (nqFresh && nqLast > 0 ? CbJson.Num(nqLast) : "null") + ",\"MNQ\":" + (mnqFresh && mnqLast > 0 ? CbJson.Num(mnqLast) : "null") + "}";
            check(ChartBridgeLegion.QuotesJson() == want, "legion: the prices are ChartBridge's own last trade under a minute old, else null, never an old one: " + ChartBridgeLegion.QuotesJson());

            // botsOnly: a page's new entry refused, every exit goes; off by default
            check(!ChartBridgeLegion.BotsOnly && ChartBridgeLegion.PageRefusal("order") == null, "botsOnly: off by default, a page's order goes on to the order path");
            check(ChartBridgeLegion.ReadConfig("botsOnly", "true") && ChartBridgeLegion.BotsOnly, "botsOnly = true is read");
            check(ChartBridgeLegion.PageRefusal("order") != null && ChartBridgeLegion.PageRefusal("plan") != null && ChartBridgeLegion.PageRefusal("groupOrder") != null, "botsOnly: order, plan and groupOrder from a page are refused");
            check(new[] { "flatten", "cancel", "cutHalf", "change", "merge", "auth", "groupPreview" }.All(t => ChartBridgeLegion.PageRefusal(t) == null), "botsOnly: every exit, a moved stop or target, the sign-in and a preview still go");
            ChartBridgeLegion.ReadConfig("botsOnly", "false");
            check(!ChartBridgeLegion.BotsOnly, "botsOnly = false is off");

            // Legion's commands: the head, the fixed list, each id once, the cid its own id
            List<string> seen = new List<string>();
            ChartBridgeLegion.RunHook = (t, m) => { lock (seen) seen.Add(t + " " + m); };
            check(ChartBridgeLegion.TakeAnswer("{\"ok\":true}") == 0 && ChartBridgeLegion.TakeAnswer("") == 0, "commands: an answer without the head carries none");
            int took = ChartBridgeLegion.TakeAnswer("legion.commands/1\nL1\t{\"type\":\"agentMode\",\"agent\":\"lane1\",\"mode\":\"shadow\"}\nbad id!\t{\"type\":\"agentStopAll\"}\nL2\t{\"type\":\"order\",\"account\":\"SIM-L\"}\nL3\t{\"type\":\"agentStopAll\",\"cid\":\"x\"}\nL4\t{\"type\":\"agentStopAll\"}\n");
            check(took == 4, "commands: four taken (a bad id skipped): " + took);
            check(WaitFor(() => { lock (seen) return seen.Count == 2; }, 3000), "commands: two reach the handlers");
            lock (seen)
            {
                check(seen.Contains("agentMode {\"type\":\"agentMode\",\"agent\":\"lane1\",\"mode\":\"shadow\",\"cid\":\"L1\"}"), "commands: a bot's mode, its cid the command's id: " + string.Join(" | ", seen));
                check(seen.Contains("agentStopAll {\"type\":\"agentStopAll\",\"cid\":\"L4\"}"), "commands: Stop all automation");
            }
            WaitFor(() => ChartBridgeLegion.AcksJson().Contains("\"L4\""), 3000);
            string acks = ChartBridgeLegion.AcksJson();
            check(acks.Contains("{\"id\":\"L2\",\"type\":\"order\",\"ok\":false,\"text\":\"not a Legion command: order\""), "commands: an order is never a Legion command: " + acks);
            check(acks.Contains("{\"id\":\"L3\",\"type\":\"agentStopAll\",\"ok\":false,\"text\":\"a Legion command carries no cid of its own\""), "commands: a command with a cid of its own is refused");
            check(ChartBridgeLegion.TakeAnswer("legion.commands/1\nL1\t{\"type\":\"agentMode\",\"agent\":\"lane1\",\"mode\":\"auto\"}") == 0, "commands: an id already run is never run again");
            // one at a time, in order, across answers (the review: a Stop never races an Arm sent before it)
            lock (seen) seen.Clear();
            List<string> order = new List<string>();
            ChartBridgeLegion.RunHook = (t, m) => { Thread.Sleep(t == "agentMode" ? 150 : 0); lock (order) order.Add(t); };
            ChartBridgeLegion.TakeAnswer("legion.commands/1\nO1\t{\"type\":\"agentMode\",\"agent\":\"lane1\",\"mode\":\"auto\"}");
            ChartBridgeLegion.TakeAnswer("legion.commands/1\nO2\t{\"type\":\"agentStopAll\"}");
            check(WaitFor(() => { lock (order) return order.Count == 2; }, 3000), "commands: both run");
            lock (order) check(string.Join(",", order) == "agentMode,agentStopAll", "commands: the Arm sent first runs first, the Stop after it: " + string.Join(",", order));
            ChartBridgeLegion.RunHook = (t, m) => { lock (seen) seen.Add(t + " " + m); };
            // a press's own answer: its FAILED text makes the ack not ok (the review)
            check(ChartBridgeLegion.AckOk(null, "Stop all: 2 stopped") && !ChartBridgeLegion.AckOk(null, "Stop all: 2 stopped. FAILED, stop it on Legion's Cohorts now: lane9")
                  && !ChartBridgeLegion.AckOk("refused", null) && ChartBridgeLegion.AckOk(null, null), "commands: a press's FAILED answer is not ok");
            check(ChartBridgeLegion.RunningPage == null, "commands: no page is among the clients outside a command");
            int pagesBefore = ChartBridgeServer.AllClients().Count;
            ChartBridgeLegion.RunningPage = new ChartBridgeClient(null, -42);
            check(ChartBridgeServer.AllClients().Count == pagesBefore + 1, "commands: a running command's page hears every trader page's messages");
            ChartBridgeLegion.RunningPage = null;
            // the outcomes travel in the feed until one carrying them was taken
            ChartBridgeLegion.Clear(); clock += 6000;
            ChartBridgeLegion.RunHook = null;
            ChartBridgeLegion.Run("R1", "{\"type\":\"agentStopAll\"}");   // the real handler, the agent channel off here: refused with its own words
            string a1 = ChartBridgeLegion.AcksJson();
            check(a1.Contains("\"id\":\"R1\"") && a1.Contains("\"ok\":false") && (a1.Contains("agent channel is off") || a1.Contains("trading is off")), "commands: the page's own handler decides, its refusal carried back: " + a1);
            check(ChartBridgeLegion.MaybeSend(ChartBridgeLegion.Core("{}", "{}", new string[0], "{}")) && WaitFor(() => Count() >= 1, 3000) && Idle(), "commands: the next feed is sent");
            check(Last()[2].Contains("\"acks\":[{\"id\":\"R1\"") && WaitFor(() => ChartBridgeLegion.AcksJson() == "[]", 3000), "commands: the feed carried the outcome, then it is dropped");
            // Legion's answer with a command is run once
            int before2 = Count();
            answerBody = "legion.commands/1\nA1\t{\"type\":\"agentStopAll\"}\n";
            clock += 6000;
            ChartBridgeLegion.MaybeSend(ChartBridgeLegion.Core("{}", "{}", new string[0], "{}", "[]", "{}") + ",\"n\":9");
            check(WaitFor(() => ChartBridgeLegion.AcksJson().Contains("\"A1\""), 3000), "commands: a command in Legion's answer runs: " + ChartBridgeLegion.AcksJson());
            answerBody = null;
            // a group's Type may be live (0.8.0)
            System.Reflection.MethodInfo ft = typeof(ChartBridgeGroups).GetMethod("FileType", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            object[] args = { "live", null };
            check((bool)ft.Invoke(null, args) && (string)args[1] == "live", "groups: a group's Type may be live");
            object[] bad = { "personal", null };
            check(!(bool)ft.Invoke(null, bad), "groups: any other Type is still refused");
        }
        finally
        {
            try { legion.Stop(); } catch (Exception) { }
            try { File.Delete(tokenFile); } catch (Exception) { }
            ChartBridgeLegion.NowMs = nowWas; ChartBridgeLegion.TimeoutMs = timeoutWas;
            ChartBridgeLegion.ResetConfig(); ChartBridgeLegion.Clear(); ChartBridgeLegion.RunHook = null;
        }
    }
}
