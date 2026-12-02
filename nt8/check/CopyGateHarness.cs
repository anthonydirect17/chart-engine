// ChartBridge 0.6.27 on Mono (inside check:orders): /diag copyGate, what the PC updater (nt8/update-pc.ps1) asks before it
// copies a new ChartBridge into AddOns by itself (plan step 5). Counts only, never a name; read only (no order is placed,
// changed or cancelled by asking). Made-up accounts only (EVAL-A, FUNDED-B, Sim101, Playback101); nothing reaches a broker.
using System;
using System.Collections.Generic;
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
    static string Gate() { return ChartBridgeServer.CopyGateJson(); }
    static void Want(string want, string what) { string got = Gate(); Check(got == want, "copyGate " + what + ": " + got + " (want " + want + ")"); }

    public static void Run(Action<bool, string> check)
    {
        Check = check;
        List<Account> allWas = Account.All.ToList();
        FieldInfo botMode = typeof(ChartBridgeBot).GetField("mode", PS);
        FieldInfo agentsField = typeof(ChartBridgeAgents).GetField("agents", PS);
        object botWas = botMode.GetValue(null), agentsWas = agentsField.GetValue(null);
        try
        {
            ChartBridgeAccounts.Clear();
            Account.All.Clear();
            Want("{\"listed\":0,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "no account at all (the updater waits on listed 0)");

            Account evalA = NewAccount("EVAL-A", ConnectionStatus.Connected);
            Account fundedB = NewAccount("FUNDED-B", ConnectionStatus.Connected);
            Account sim = NewAccount("Sim101", ConnectionStatus.Connected);
            NewAccount("Playback101", ConnectionStatus.Connected);
            foreach (Account a in Account.All) ChartBridgeAccounts.SeenConnected(a);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "three flat accounts (Playback never counts)");
            Check(!Gate().Contains("EVAL") && !Gate().Contains("Sim101"), "copyGate names no account");

            Instrument nq = new Instrument { FullName = "NQ 12-26" };
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Long, Quantity = 1 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":1,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a long position");
            evalA.Positions.Clear();
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Flat, Quantity = 0 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a flat position row is flat");
            evalA.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Flat, Quantity = 2 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":1,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a quantity on a row that says flat counts (careful)");
            evalA.Positions.Clear();

            foreach (OrderState st in new[] { OrderState.Initialized, OrderState.Submitted, OrderState.Accepted, OrderState.TriggerPending, OrderState.Working, OrderState.ChangePending, OrderState.CancelPending, OrderState.PartFilled, OrderState.Unknown })
            {
                fundedB.Orders.Clear();
                fundedB.Orders.Add(new Order { Account = fundedB, Instrument = nq, OrderState = st });
                Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":1,\"botArmed\":false,\"agentsArmed\":0}", "an order " + st + " may still fill");
            }
            fundedB.Orders.Clear();
            foreach (OrderState st in new[] { OrderState.Filled, OrderState.Cancelled, OrderState.Rejected }) fundedB.Orders.Add(new Order { Account = fundedB, Instrument = nq, OrderState = st });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "done orders (filled, cancelled, rejected) are not working");
            fundedB.Orders.Clear();

            sim.Connection.Status = ConnectionStatus.ConnectionLost;
            Want("{\"listed\":3,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a connection lost: not known");
            sim.Positions.Add(new Position { Instrument = nq, MarketPosition = MarketPosition.Short, Quantity = 1 });
            Want("{\"listed\":3,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a position on an account not connected is not known (counted there, not read)");
            sim.Positions.Clear();
            sim.Connection.Status = ConnectionStatus.Connected;
            Account.All.Remove(fundedB);
            Want("{\"listed\":2,\"notKnown\":1,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "seen Connected this run and no longer listed: not known");
            Account.All.Add(fundedB);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "listed again");

            botMode.SetValue(null, "copilot");
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":true,\"agentsArmed\":0}", "the personal bot in copilot is armed");
            botMode.SetValue(null, "auto");
            Check(Gate().Contains("\"botArmed\":true"), "the personal bot in auto is armed");
            botMode.SetValue(null, "shadow");

            ChartBridgeAgent t1 = new ChartBridgeAgent("t1", 0), t2 = new ChartBridgeAgent("t2", 0);
            agentsField.SetValue(null, new[] { t1, t2 });
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "two agents in shadow");
            typeof(ChartBridgeAgent).GetField("mode", PI).SetValue(t1, "auto");
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":1}", "an agent in auto (a lane in Auto)");
            typeof(ChartBridgeAgent).GetField("mode", PI).SetValue(t1, "shadow");
            typeof(ChartBridgeAgent).GetField("autoRestorePending", PI).SetValue(t2, true);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":1}", "an agent about to get a saved Auto back is armed");
            typeof(ChartBridgeAgent).GetField("autoRestorePending", PI).SetValue(t2, false);

            evalA.Orders.Add(null);
            Check(Gate().Contains("\"working\":1"), "an order NinjaTrader lists as null counts as working (careful)");
            evalA.Orders.Clear();
            Account.All.Add(null);
            Want("{\"listed\":3,\"notKnown\":0,\"positions\":0,\"working\":0,\"botArmed\":false,\"agentsArmed\":0}", "a null in the list is skipped");
            Account.All.Remove(null);
        }
        catch (Exception ex) { Check(false, "copy gate harness threw: " + ex); }
        finally
        {
            botMode.SetValue(null, botWas);
            agentsField.SetValue(null, agentsWas);
            ChartBridgeAccounts.Clear();
            Account.All.Clear(); Account.All.AddRange(allWas);
        }
    }
}
