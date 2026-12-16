// ChartBridge 0.8.0 on Mono (inside check:orders): the heartbeat file (ChartBridgeHeartbeat in nt8/ChartBridge.cs), which a watcher on
// the same PC reads to tell Anthony when NinjaTrader is closed, sits at its sign-in window or a connection drops (ServerWatch,
// Anthony 2026-12-09). Its exact shape, connection names only (never an account, a user name or a password), written whole and put
// in place (a temp file beside it, then replaced), the off switch, a full path elsewhere, a write error that never throws and is said
// once, the 60 s timer started and stopped, and /diag's part. Made-up connection names, accounts and sign-ins only.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static class HeartbeatHarness
{
    static int OutputCount(string part) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Count(l => l.Contains(part)); }
    static bool WaitFor(Func<bool> ok, int ms) { DateTime end = DateTime.UtcNow.AddMilliseconds(ms); while (DateTime.UtcNow < end) { if (ok()) return true; Thread.Sleep(20); } return ok(); }
    static string Read(string f) { try { return File.ReadAllText(f); } catch (Exception) { return null; } }

    public static void Run(Action<bool, string> check)
    {
        string dirWas = NinjaTrader.Core.Globals.UserDataDir;
        Func<double> nowWas = ChartBridgeHeartbeat.NowMs;
        List<Connection> connsWas;
        lock (Connection.Connections) connsWas = Connection.Connections.ToList();
        List<Account> accountsWas = Account.All.ToList();
        string home = Path.Combine(Path.GetTempPath(), "cb-heartbeat-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(home, "ChartBridge"));
        NinjaTrader.Core.Globals.UserDataDir = home;
        try { Checks(check, home); }
        finally
        {
            ChartBridgeHeartbeat.Stop();
            ChartBridgeHeartbeat.ResetConfig();
            ChartBridgeHeartbeat.NowMs = nowWas;
            lock (Connection.Connections) { Connection.Connections.Clear(); Connection.Connections.AddRange(connsWas); }
            Account.All.Clear(); Account.All.AddRange(accountsWas);
            NinjaTrader.Core.Globals.UserDataDir = dirWas;
            try { Directory.Delete(home, true); } catch (Exception) { }
        }
    }

    static void Checks(Action<bool, string> check, string home)
    {
        // ---------------------------------------------------------- the default path and the timer's period
        ChartBridgeHeartbeat.ResetConfig();
        string def = Path.Combine(home, "ChartBridge", "heartbeat.json");
        check(ChartBridgeHeartbeat.On && ChartBridgeHeartbeat.FilePath == def && ChartBridgeHeartbeat.DefaultPath == def,
              "default: on, <NinjaTrader's user data folder>/ChartBridge/heartbeat.json (UserDataDir, never a typed user path): " + ChartBridgeHeartbeat.FilePath);
        check(ChartBridgeHeartbeat.EveryMs == 60000 && ChartBridgeHeartbeat.Format == "chartbridge.heartbeat/1", "every 60 s, format chartbridge.heartbeat/1");

        // ---------------------------------------------------------- the shape: connection names and status only
        lock (Connection.Connections)
        {
            Connection.Connections.Clear();
            Connection.Connections.Add(new Connection { Options = new ConnectOptions { Name = "Lucid", UserName = "made-up-user-77", Password = "made-up-pass-88" }, Status = ConnectionStatus.Connected, PriceStatus = ConnectionStatus.Connected });
            Connection.Connections.Add(new Connection { Options = new ConnectOptions { Name = "Live", UserName = "made-up-user-99" }, Status = ConnectionStatus.ConnectionLost });
            Connection.Connections.Add(new Connection { Options = new ConnectOptions { Name = "Apex" }, Status = ConnectionStatus.Connecting });
            Connection.Connections.Add(new Connection { Options = new ConnectOptions { Name = "Sim \"Feed\"" }, Status = ConnectionStatus.Disconnecting });
            Connection.Connections.Add(new Connection { Options = null, Status = ConnectionStatus.Disconnected });
            Connection.Connections.Add(null);
        }
        Account.All.Clear();
        Account.All.Add(new Account { Name = "MADEUP-ACCT-123456", Connection = Connection.Connections[0] });
        ChartBridgeHeartbeat.NowMs = () => 1796000000123.7;
        bool ok = ChartBridgeHeartbeat.WriteNow();
        string text = Read(def);
        string want = "{\"format\":\"chartbridge.heartbeat/1\",\"at\":1796000000123,\"version\":\"" + ChartBridgeServer.Version + "\",\"connections\":[" +
                      "{\"name\":null,\"status\":\"disconnected\",\"price\":\"connected\"},{\"name\":\"Apex\",\"status\":\"connecting\",\"price\":\"connected\"}," +
                      "{\"name\":\"Live\",\"status\":\"connectionlost\",\"price\":\"connected\"}," +
                      "{\"name\":\"Lucid\",\"status\":\"connected\",\"price\":\"connected\"},{\"name\":\"Sim \\\"Feed\\\"\",\"status\":\"disconnecting\",\"price\":\"connected\"}]}";
        check(ok && text == want, "shape: format, at (whole UTC ms), version, connections sorted by name, status in lower case, a name not readable null: " + text);
        check(text != null && text.Contains("\"version\":\"" + ChartBridgeServer.Version + "\""), "this ChartBridge's version in the file (" + ChartBridgeServer.Version + ")");
        check(text != null && !text.Contains("made-up-user") && !text.Contains("made-up-pass") && !text.Contains("MADEUP-ACCT") && !Regex.IsMatch(text, "\"(user|account|password|accounts)\""),
              "connection names only: never the user name, the password or an account");
        check(!File.Exists(def + ".tmp"), "no temp file left beside it");
        check(ChartBridgeHeartbeat.Connections().Count == 5, "a null entry in NinjaTrader's list is skipped");

        // a long name is cut to 64 characters
        lock (Connection.Connections) Connection.Connections.Add(new Connection { Options = new ConnectOptions { Name = new string('N', 100) }, Status = ConnectionStatus.Connected });
        check(ChartBridgeHeartbeat.Connections().Any(c => c[0] == new string('N', 64)), "a name longer than 64 characters is cut to 64");
        lock (Connection.Connections) Connection.Connections.RemoveAt(Connection.Connections.Count - 1);

        // ---------------------------------------------------------- the atomic replace
        File.WriteAllText(def + ".tmp", "{\"format\":\"chartbridge.heart");   // a half file left by a crash mid-write
        ChartBridgeHeartbeat.NowMs = () => 1796000060123;
        lock (Connection.Connections) Connection.Connections[0].Status = ConnectionStatus.Disconnected;
        ok = ChartBridgeHeartbeat.WriteNow();
        string text2 = Read(def);
        check(ok && text2 != null && text2.StartsWith("{\"format\":\"chartbridge.heartbeat/1\",\"at\":1796000060123,") && text2.EndsWith("]}") && text2.Contains("{\"name\":\"Lucid\",\"status\":\"disconnected\",\"price\":\"connected\"}"),
              "replaced whole: the next write's time and status, a leftover half temp file overwritten: " + text2);
        check(!File.Exists(def + ".tmp") && Directory.GetFiles(Path.GetDirectoryName(def)).Length == 1, "after a replace only heartbeat.json is in the folder (no temp, no backup)");
        lock (Connection.Connections) { Connection.Connections[0].Status = ConnectionStatus.Connected; Connection.Connections[0].PriceStatus = ConnectionStatus.ConnectionLost; }
        ChartBridgeHeartbeat.WriteNow();
        string text3 = Read(def);
        check(text3 != null && text3.Contains("{\"name\":\"Lucid\",\"status\":\"connected\",\"price\":\"connectionlost\"}"),
              "the price feed is reported apart: orders connected, prices lost reads price connectionlost: " + text3);
        lock (Connection.Connections) Connection.Connections[0].PriceStatus = ConnectionStatus.Connected;
        lock (Connection.Connections) Connection.Connections.Clear();
        ok = ChartBridgeHeartbeat.WriteNow();
        check(ok && Read(def) == "{\"format\":\"chartbridge.heartbeat/1\",\"at\":1796000060123,\"version\":\"" + ChartBridgeServer.Version + "\",\"connections\":[]}", "no connection: an empty list, still written: " + Read(def));

        // ---------------------------------------------------------- the config key
        check(!ChartBridgeHeartbeat.ReadConfig("heartbeat", "off") && !ChartBridgeHeartbeat.ReadConfig("heartbeatfile", "off"), "only the key heartbeatFile is taken");
        check(ChartBridgeHeartbeat.ReadConfig("heartbeatFile", "OFF") && !ChartBridgeHeartbeat.On && ChartBridgeHeartbeat.FilePath == null, "heartbeatFile = off (any case): off");
        File.Delete(def);
        check(!ChartBridgeHeartbeat.WriteNow() && !File.Exists(def), "off: nothing written");
        int offLines = OutputCount("heartbeat file is off");
        ChartBridgeHeartbeat.Start();
        check(!ChartBridgeHeartbeat.Running && OutputCount("heartbeat file is off") == offLines + 1, "off: no timer, one Output line says so");
        string d = ChartBridgeHeartbeat.DiagJson();
        check(d.StartsWith("{\"on\":false,\"path\":null,") && d.Contains("\"running\":false"), "off: /diag heartbeat on false, no path: " + d);
        check(ChartBridgeHeartbeat.ReadConfig("heartbeatFile", "") && ChartBridgeHeartbeat.FilePath == def, "heartbeatFile with no value: the default");

        string other = Path.Combine(home, "watch", "deep", "hb.json");
        check(ChartBridgeHeartbeat.ReadConfig("heartbeatFile", "\"" + other + "\"") && ChartBridgeHeartbeat.FilePath == other, "a full path (quotes allowed) moves it: " + ChartBridgeHeartbeat.FilePath);
        check(ChartBridgeHeartbeat.WriteNow() && File.Exists(other) && Read(other).StartsWith("{\"format\":\"chartbridge.heartbeat/1\""), "its folder is made when missing, and the file written there");
        int badLines = OutputCount("heartbeatFile must be a full path");
        check(ChartBridgeHeartbeat.ReadConfig("heartbeatFile", "hb.json") && ChartBridgeHeartbeat.FilePath == def && OutputCount("heartbeatFile must be a full path") == badLines + 1,
              "a relative path: the default is used, said once in the Output window");
        check(ChartBridgeHeartbeat.ReadConfig("heartbeatFile", Path.Combine(home, "dir") + Path.DirectorySeparatorChar) && ChartBridgeHeartbeat.FilePath == def, "a folder (ends in a separator): the default is used");

        // ---------------------------------------------------------- a write error never throws, and is said once
        string blocker = Path.Combine(home, "blocker");
        File.WriteAllText(blocker, "a file where the folder should be");
        string blocked = Path.Combine(blocker, "hb.json");
        ChartBridgeHeartbeat.ReadConfig("heartbeatFile", blocked);
        int failLines = OutputCount("heartbeat file could not be written"), backLines = OutputCount("heartbeat file written again");
        bool threw = false, w1 = true, w2 = true;
        try { w1 = ChartBridgeHeartbeat.WriteNow(); w2 = ChartBridgeHeartbeat.WriteNow(); } catch (Exception) { threw = true; }
        check(!threw && !w1 && !w2, "a write error: WriteNow says false and never throws");
        check(OutputCount("heartbeat file could not be written") == failLines + 1, "two failed writes: said once in the Output window");
        d = ChartBridgeHeartbeat.DiagJson();
        check(Regex.IsMatch(d, "\"lastError\":\"[^\"]+\"") && d.Contains("\"failures\":2"), "/diag heartbeat: the last error and the count: " + d);
        threw = false;
        try { ChartBridgeHeartbeat.NowMs = () => { throw new InvalidOperationException("clock"); }; w1 = ChartBridgeHeartbeat.WriteNow(); } catch (Exception) { threw = true; }
        check(!threw && !w1, "a throw inside (the clock) never leaves WriteNow");
        ChartBridgeHeartbeat.NowMs = () => 1796000120000;
        File.Delete(blocker);
        check(ChartBridgeHeartbeat.WriteNow() && File.Exists(blocked) && OutputCount("heartbeat file written again") == backLines + 1, "fixed: written again, said once");
        d = ChartBridgeHeartbeat.DiagJson();
        check(d.Contains("\"lastError\":null") && d.Contains("\"lastWrite\":1796000120000") && d.Contains("\"path\":" + NinjaTrader.NinjaScript.AddOns.CbJson.Str(blocked)),
              "/diag heartbeat: the path in use, the last write, no error: " + d);

        // ---------------------------------------------------------- the timer: a write at once, then every 60 s; stopped with ChartBridge
        ChartBridgeHeartbeat.ResetConfig();
        File.Delete(def);
        ChartBridgeHeartbeat.NowMs = () => 1796000180000;
        ChartBridgeHeartbeat.Start();
        check(ChartBridgeHeartbeat.Running && WaitFor(() => { string t = Read(def); return t != null && t.Contains("\"at\":1796000180000"); }, 5000), "Start: running, the first write at once");
        d = ChartBridgeHeartbeat.DiagJson();
        check(d.StartsWith("{\"on\":true,") && d.Contains("\"everySec\":60") && d.Contains("\"running\":true") && d.Contains("\"failures\":0"), "/diag heartbeat while running: " + d);
        ChartBridgeHeartbeat.Stop();
        ChartBridgeHeartbeat.NowMs = () => 1796000240000;
        Thread.Sleep(200);
        check(!ChartBridgeHeartbeat.Running && Read(def).Contains("\"at\":1796000180000"), "Stop: no timer, the file left as it was (it goes stale)");
    }
}
