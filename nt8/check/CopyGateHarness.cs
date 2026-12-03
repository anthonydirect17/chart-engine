// ChartBridge 0.6.27 on Mono (inside check:orders): /diag copyGate, what the PC updater (nt8/update-pc.ps1) asks before it
// copies a new ChartBridge into AddOns by itself (plan step 5). Counts only, never a name; read only (no order is placed,
// changed or cancelled by asking). Made-up accounts only (EVAL-A, FUNDED-B, Sim101, Playback101, and the saved-only ones
// FUNDED-C, EVAL-E, PA-F, LIVE-G, OLD-D); nothing reaches a broker. Review 2: every account ChartBridge knows from its saved
// files and NinjaTrader does not list is not known (item 1); the NinjaScript Editor read from inside NinjaTrader (item 3).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static class CopyGateHarness
{
    static Action<bool, string> Check;
    const BindingFlags PS = BindingFlags.NonPublic | BindingFlags.Static;
    const BindingFlags PI = BindingFlags.NonPublic | BindingFlags.Instance;

    static Account NewAccount(string name, ConnectionStatus st) { Account a = new Account { Name = name, Connection = new Connection { Status = st } }; Account.All.Add(a); return a; }
    static string Gate() { return ChartBridgeServer.CopyGateJson(true); }   // as the updater asks (/diag?copyGate=1)
    static void Want(string want, string what) { string got = Gate(); Check(got == want, "copyGate " + what + ": " + got + " (want " + want + ")"); }
    // flat, nothing armed, the editor closed: only listed and notKnown vary
    static string Flat(int listed, int notKnown) { return "{\"listed\":" + listed + ",\"notKnown\":" + notKnown + ",\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}"; }
    static string folder;
    static long Ms() { return (long)ChartBridgeTime.NowUtcMs(); }
    static void Files(string accounts, string detail, string groups, string personal)
    {
        foreach (string f in new[] { "accounts.txt", "accounts-detail.txt", "groups.txt", "personal-account.txt" }) { string q = Path.Combine(folder, f); if (File.Exists(q)) File.Delete(q); }
        if (accounts != null) File.WriteAllText(Path.Combine(folder, "accounts.txt"), ChartBridgeAccounts.Header + "\n" + accounts);
        if (detail != null) File.WriteAllText(Path.Combine(folder, "accounts-detail.txt"), ChartBridgeAccounts.DetailHeader + "\n" + detail);
        if (groups != null) File.WriteAllText(Path.Combine(folder, "groups.txt"), groups);
        if (personal != null) File.WriteAllText(Path.Combine(folder, "personal-account.txt"), personal);
    }
    // a start (or an F5): the saved files read again, nothing seen Connected yet this run; then the listed ones that are Connected are seen
    static void Start() { ChartBridgeAccounts.StartNow(ChartBridgeTime.NowUtcMs()); ChartBridgeBranches.LoadPersonal(); foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a); }
    static readonly List<string[]> ClosedWindows = new List<string[]> { new[] { "NinjaTrader.Gui.ControlCenter", "Control Center" }, new[] { "NinjaTrader.Gui.NinjaScript.OutputWindow", "NinjaScript Output" } };

    public static void Run(Action<bool, string> check)
    {
        Check = check;
        List<Account> allWas = Account.All.ToList();
        FieldInfo botMode = typeof(ChartBridgeBot).GetField("mode", PS);
        FieldInfo agentsField = typeof(ChartBridgeAgents).GetField("agents", PS);
        object botWas = botMode.GetValue(null), agentsWas = agentsField.GetValue(null);
        string dirWas = NinjaTrader.Core.Globals.UserDataDir;
        FieldInfo personalField = typeof(ChartBridgeBranches).GetField("personal", PS), personalUnreadField = typeof(ChartBridgeBranches).GetField("personalUnread", PS);
        object personalWas = personalField.GetValue(null), personalUnreadWas = personalUnreadField.GetValue(null);
        Func<List<string[]>> hookWas = ChartBridgeServer.EditorWindowsHook;
        bool checksWas = ChartBridgeSwitches.Get("accountChecks");
        string home = Path.Combine(Path.GetTempPath(), "cb-copygate-" + Guid.NewGuid().ToString("N"));
        folder = Path.Combine(home, "ChartBridge");
        Directory.CreateDirectory(folder);
        NinjaTrader.Core.Globals.UserDataDir = home;
        try
        {
            EditorChecks();
            ChartBridgeServer.EditorWindowsHook = () => new List<string[]>(ClosedWindows);
            personalField.SetValue(null, null); personalUnreadField.SetValue(null, false);
            ChartBridgeAccounts.Clear();
            Account.All.Clear();
            Want("{\"listed\":0,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "no account at all (the updater waits on listed 0)");

            Account evalA = NewAccount("EVAL-A", ConnectionStatus.Connected);
            Account fundedB = NewAccount("FUNDED-B", ConnectionStatus.Connected);
            Account sim = NewAccount("Sim101", ConnectionStatus.Connected);
            NewAccount("Playback101", ConnectionStatus.Connected);
            foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "three flat accounts (Playback never counts)");
            Check(!Gate().Contains("EVAL") && !Gate().Contains("Sim101"), "copyGate names no account");

            Instrument nq = new Instrument { FullName = "NQ 12-26" };
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Long, Quantity = 1 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":1,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a long position");
            evalA.Positions.Clear();
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Flat, Quantity = 0 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a flat position row is flat");
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Flat, Quantity = 2 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":1,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a quantity on a row that says flat counts (careful)");
            evalA.Positions.Clear();

            foreach (OrderState st in new[] { OrderState.Initialized, OrderState.Submitted, OrderState.Accepted, OrderState.TriggerPending, OrderState.Working, OrderState.ChangePending, OrderState.CancelPending, OrderState.PartFilled, OrderState.Unknown })
            {
                fundedB.Orders.Clear();
                fundedB.Orders.Add(new Order { Account = fundedB, Instrument = nq, OrderState = st });
                Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":1,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "an order " + st + " may still fill");
            }
            fundedB.Orders.Clear();
            foreach (OrderState st in new[] { OrderState.Filled, OrderState.Cancelled, OrderState.Rejected }) fundedB.Orders.Add(new Order { Account = fundedB, Instrument = nq, OrderState = st });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "done orders (filled, cancelled, rejected) are not working");
            fundedB.Orders.Clear();

            sim.Connection.Status = ConnectionStatus.ConnectionLost;
            Want("{\"listed\":3,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a connection lost: not known");
            sim.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Short, Quantity = 1 });
            Want("{\"listed\":3,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a position on an account not connected is not known (counted there, not read)");
            sim.Positions.Clear();
            sim.Connection.Status = ConnectionStatus.Connected;
            Account.All.Remove(fundedB);
            Want("{\"listed\":2,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "seen Connected this run and no longer listed: not known");
            Account.All.Add(fundedB);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "listed again");

            botMode.SetValue(null, "copilot");
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":true,\"agentsArmed\":0,\"editor\":\"closed\"}", "the personal bot in copilot is armed");
            botMode.SetValue(null, "auto");
            Check(Gate().Contains("\"botArmed\":true"), "the personal bot in auto is armed");
            botMode.SetValue(null, "shadow");

            ChartBridgeAgent t1 = new ChartBridgeAgent("t1", 0), t2 = new ChartBridgeAgent("t2", 0);
            agentsField.SetValue(null, new[] { t1, t2 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "two agents in shadow");
            typeof(ChartBridgeAgent).GetField("mode", PI).SetValue(t1, "auto");
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":1,\"editor\":\"closed\"}", "an agent in auto (a lane in Auto)");
            typeof(ChartBridgeAgent).GetField("mode", PI).SetValue(t1, "shadow");
            typeof(ChartBridgeAgent).GetField("autoRestorePending", PI).SetValue(t2, true);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":1,\"editor\":\"closed\"}", "an agent about to get a saved Auto back is armed");
            typeof(ChartBridgeAgent).GetField("autoRestorePending", PI).SetValue(t2, false);

            evalA.Orders.Add(null);
            Check(Gate().Contains("\"working\":1"), "an order NinjaTrader lists as null counts as working (careful)");
            evalA.Orders.Clear();
            Account.All.Add(null);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0,\"editor\":\"closed\"}", "a null in the list is skipped");
            Account.All.Remove(null);

            SavedFiles(evalA, fundedB, sim);
        }
        catch (Exception ex) { Check(false, "copy gate harness threw: " + ex); }
        finally
        {
            botMode.SetValue(null, botWas);
            agentsField.SetValue(null, agentsWas);
            ChartBridgeServer.EditorWindowsHook = hookWas;
            ChartBridgeAccounts.Clear();
            NinjaTrader.Core.Globals.UserDataDir = dirWas;
            personalField.SetValue(null, personalWas); personalUnreadField.SetValue(null, personalUnreadWas);
            ChartBridgeSwitches.Note("accountChecks", checksWas ? "on" : "off");
            Account.All.Clear(); Account.All.AddRange(allWas);
            try { Directory.Delete(home, true); } catch (Exception) { }
        }
    }

    // Review 2 item 1: an account whose connection never came up this run (after NinjaTrader's start, or an F5) is not listed by
    // NinjaTrader and was never seen Connected; ChartBridge still knows it from its saved files, so it is not known (wait), when
    // it is ticked to trade, a group seat or the personal pick (Anthony 2026-12-03: "Ignore unticked accounts").
    static void SavedFiles(Account evalA, Account fundedB, Account sim)
    {
        ChartBridgeSwitches.Note("accountChecks", "on");   // its default (accounts.txt and accounts-detail.txt are read only with it on)
        long t = Ms();
        string three = "trade\t" + t + "\tEVAL-A\noff\t" + t + "\tFUNDED-B\ntrade\t" + t + "\tSim101\n";
        Files(three, null, null, null); Start();
        Want(Flat(3, 0), "saved files naming only listed, Connected accounts: nothing not known");

        Files(three + "trade\t" + t + "\tFUNDED-C\n", null, null, null); Start();
        Want(Flat(3, 1), "a checkmarked account in accounts.txt that NinjaTrader does not list (its connection never came up this run): not known");
        Files(three + "off\t" + t + "\tFUNDED-C\n", "connected\t" + t + "\tFUNDED-C\n", null, null); Start();
        Want(Flat(3, 0), "Anthony 2026-12-03, Ignore unticked accounts: an account unticked (off) in accounts.txt, not listed, never holds the copy");
        Files(three + "archived\t" + t + "\tOLD-D\n", "connected\t" + t + "\tOLD-D\n", null, null); Start();
        Want(Flat(3, 0), "an archived account never holds the copy, in accounts.txt or accounts-detail.txt");
        Files(three, "connected\t" + t + "\tEVAL-E\n", null, null); Start();
        Want(Flat(3, 0), "an account only in accounts-detail.txt (seen Connected once), not listed now: never counts");
        Files(three, "not a detail file\n", null, null); Start();
        Want(Flat(3, 0), "an accounts-detail.txt that is not ChartBridge's: nothing it holds counts, so nothing is added");
        Files(three, null, ChartBridgeGroups.Header + "\n#\ngroup\tg1\tLucid\ton\t-\t2000\teod\t-\t50000\t-\nmember\tPA-F\tg1\nmember\tEVAL-A\tg1\n", null); Start();
        Want(Flat(3, 1), "a group seat NinjaTrader does not list: not known (a listed seat is not)");
        ChartBridgeFiles.SavePersonalAccount(Path.Combine(folder, "personal-account.txt"), "LIVE-G"); Start();
        Want(Flat(3, 2), "the personal pick, not listed: not known too");
        Files(three, null, null, null); Start();
        Want(Flat(3, 0), "the files back to listed accounts only");

        Files(three + "trade\t" + t + "\tFUNDED-C\n", null, null, null); Start();
        Account fundedC = new Account { Name = "FUNDED-C", Connection = new Connection { Status = ConnectionStatus.Connecting } };
        Account.All.Add(fundedC);
        Want(Flat(4, 1), "listed but not Connected yet: not known once, not twice");
        fundedC.Connection.Status = ConnectionStatus.Connected;
        Want(Flat(4, 0), "its connection came up: known");
        Account.All.Remove(fundedC);
        Want(Flat(3, 1), "listed no more: not known again");

        Files("trade\tnot-a-time\tEVAL-A\n", null, null, null); Start();
        Want(Flat(3, 1), "accounts.txt there but not readable: one not known (what it names cannot be told)");
        Files(three, null, "not a groups file\n", null); Start();
        Want(Flat(3, 1), "groups.txt there but not readable: one not known");
        Files(three, null, null, "# junk\nnothing here\n"); Start();
        Want(Flat(3, 1), "personal-account.txt there but naming nothing readable: one not known");
        Files(three + "trade\t" + t + "\tFUNDED-C\n", null, null, null); Start();
        Check(!Gate().Contains("FUNDED") && !Gate().Contains("EVAL"), "copyGate names no account, a saved one neither");
        Files(null, null, null, null); Start();
    }

    // Review 2 item 3: the NinjaScript Editor, read from inside NinjaTrader (its own window list): by its type or its title.
    static void EditorChecks()
    {
        Check(ChartBridgeServer.EditorWindowsHook == null && ChartBridgeServer.EditorState() == "unknown", "the editor here (Mono, no WPF application): unknown, so the updater waits");
        Func<List<string[]>, string> of = ChartBridgeServer.EditorOf;
        Check(of(new List<string[]>(ClosedWindows)) == "closed", "the Control Center and the Output window only: closed");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.Chart.Chart", "Chart - NQ 12-26" } }) == "closed", "a chart is not the editor");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.NinjaScript.Editor.EditorView", null } }) == "open", "the editor by its type (a NinjaScript class named Editor), its title not read (another UI thread)");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.NinjaScript.NinjaScriptEditor", null } }) == "open", "the editor by its type (NinjaScriptEditor)");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.Tools.NTWindow", "NinjaScript Editor - ChartBridge" } }) == "open", "the editor by its title, with a file name");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.Tools.NTWindow", "ninjascript editor" } }) == "open", "the title in any case");
        Check(of(new List<string[]>(ClosedWindows) { null }) == "unknown", "a window not read: unknown");
        Check(of(new List<string[]>(ClosedWindows) { new[] { "", "x" } }) == "unknown", "a window with no type read: unknown");
        Check(of(new List<string[]>(ClosedWindows) { null, new[] { "NinjaTrader.Gui.Tools.NTWindow", "NinjaScript Editor" } }) == "open", "open wins over a window not read");
        Check(of(new List<string[]>()) == "unknown" && of(null) == "unknown", "no window at all, or the list not read: unknown");
        ChartBridgeServer.EditorWindowsHook = () => { throw new InvalidOperationException("stub: the UI thread"); };
        Check(ChartBridgeServer.EditorState() == "unknown", "a read that throws: unknown");
        ChartBridgeServer.EditorWindowsHook = () => null;
        Check(ChartBridgeServer.EditorState() == "unknown", "a read that times out (null): unknown");
        ChartBridgeServer.EditorWindowsHook = () => new List<string[]>(ClosedWindows) { new[] { "NinjaTrader.Gui.NinjaScript.Editor.EditorView", "NinjaScript Editor" } };
        Check(Gate().EndsWith(",\"editor\":\"open\"}"), "copyGate says the editor is open: " + Gate());
        ChartBridgeServer.EditorWindowsHook = () => null;
        Check(Gate().EndsWith(",\"editor\":\"unknown\"}"), "copyGate says unknown when the windows cannot be read: " + Gate());
        // a plain /diag (the page, once a minute) never reads the windows: the UI thread is not touched, editor "not asked"
        int reads = 0;
        ChartBridgeServer.EditorWindowsHook = () => { reads++; return new List<string[]>(ClosedWindows); };
        string plain = ChartBridgeServer.CopyGateJson(false);
        Check(reads == 0 && plain.EndsWith(",\"editor\":\"not asked\"}"), "copyGate not asked for: the windows are not read (" + reads + " reads): " + plain);
        string diag = (string)typeof(ChartBridgeServer).GetMethod("DiagJson", PS).Invoke(null, null);
        Check(reads == 0 && diag.Contains("\"editor\":\"not asked\"}"), "a plain /diag reads no window: " + reads + " reads");
        string asked = (string)typeof(ChartBridgeServer).GetMethod("DiagJsonForGate", PS).Invoke(null, null);
        Check(reads == 1 && asked.Contains("\"editor\":\"closed\"}"), "/diag?copyGate=1 reads them once: " + reads + " reads");
        diag = (string)typeof(ChartBridgeServer).GetMethod("DiagJson", PS).Invoke(null, null);
        Check(reads == 1 && diag.Contains("\"editor\":\"not asked\"}"), "the ask ends with its answer: a plain /diag after it reads no window");
        ChartBridgeServer.EditorWindowsHook = null;
    }
}
