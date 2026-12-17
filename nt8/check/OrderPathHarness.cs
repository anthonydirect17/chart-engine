// ChartBridge 0.8.0, the reset build's order path items (Bot-Lab notes/RESET_BUILD_PLAN_2026-12-08.md items 10 to 12), run inside
// the agent harness (check/AgentHarness.cs, its accounts, its agent and its clock). MADE-UP agents, accounts and prices only.
//  10. the early close flat: on a session the shared CME calendar closes early, the flat is the close less 5 minutes and entries
//      end a minute before it (Anthony 2026-12-06, "Five minutes early (Recommended)"), minute for minute as Bot-Lab's engine
//      (teststudio/engine.py _effective_flat_ms and _effective_until_ms);
//  11. the runner's expected position per seat, shown beside the broker's; a mismatch is a flag, never an order;
//  12. the entries held back by a limit, a bounded list on Legion's feed.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using NinjaTrader.Cbi;
using NinjaTrader.NinjaScript.AddOns;

public static partial class AgentHarness
{
    static ChartBridgeAgent.Rules R(string from, string until, string flat)
    {
        return new ChartBridgeAgent.Rules { EntryFrom = ChartBridgeAgent.ParseHm(from), EntryUntil = ChartBridgeAgent.ParseHm(until), FlatAt = ChartBridgeAgent.ParseHm(flat) };
    }
    static string Times(ChartBridgeAgent.Rules r) { return ChartBridgeAgent.Hm(r.EntryUntil) + "/" + ChartBridgeAgent.Hm(r.FlatAt) + "/" + (r.EarlyCloseMin < 0 ? "-" : ChartBridgeAgent.Hm(r.EarlyCloseMin)); }

    // The agent's flat close (named ag:manrae flat) fills at market, as FlatTime does it: the position flat and the trade ended.
    static void FillFlat(Account a, int qty)
    {
        Order close;
        lock (a.Orders) close = a.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$") && IsLive(o));
        if (close == null) { Check(false, "the flat close is there to fill"); Settle(a); return; }
        close.OrderId = "NTF" + Guid.NewGuid().ToString("N").Substring(0, 6);
        close.Filled = qty; close.AverageFillPrice = 25001; close.OrderState = OrderState.Filled;
        Update(close);
        Deliver(a.Name, close.Instrument, MarketPosition.Short, qty, 25001, close.OrderId);
        SetPos(a, close.Instrument, 0);
        ClearMoves();
        Advance(500);
        Settle(a);
    }

    static void OrderPath080()
    {
        // ------------------------------------------------------------ 10. the shared calendar's early sessions
        Part("item 10: the shared calendar's early closes", () =>
        {
            Check(ChartBridgeCme.EarlyClose(new DateTime(2026, 11, 27)) == new TimeSpan(13, 15, 0) && ChartBridgeCme.EarlyClose(new DateTime(2026, 12, 24)) == new TimeSpan(13, 15, 0),
                  "early close: the day after Thanksgiving and Christmas Eve 2026 close at 13:15 (kind early)");
            Check(ChartBridgeCme.EarlyClose(new DateTime(2026, 11, 26)) == new TimeSpan(13, 0, 0) && ChartBridgeCme.EarlyClose(new DateTime(2027, 1, 18)) == new TimeSpan(13, 0, 0),
                  "early close: a holiday halt (Thanksgiving 2026, Martin Luther King Jr. Day 2027) closes at 13:00");
            Check(ChartBridgeCme.EarlyClose(new DateTime(2026, 4, 3)) == new TimeSpan(9, 15, 0) && ChartBridgeCme.EarlyClose(new DateTime(2025, 1, 9)) == new TimeSpan(9, 30, 0),
                  "early close: the abbreviated sessions (Good Friday 2026 09:15, 2025-01-09 09:30) as the shared calendar has them");
            Check(ChartBridgeCme.EarlyClose(new DateTime(2026, 12, 25)) == null && ChartBridgeCme.EarlyClose(new DateTime(2026, 12, 23)) == null && ChartBridgeCme.EarlyClose(new DateTime(2026, 12, 26)) == null,
                  "early close: none on a closed day, a full session or a Saturday");
            Check(!ChartBridgeCme.CalendarCovers(new DateTime(2028, 11, 24)) && ChartBridgeCme.EarlyClose(new DateTime(2028, 11, 24)) == null && ChartBridgeCme.CalendarCovers(new DateTime(2027, 12, 31)),
                  "early close: past the shared calendar (2027-12-31) nothing is cut, as Bot-Lab's engine and runner (no early close is guessed)");
        });

        Part("item 10: the cut, minute for minute as Bot-Lab's engine", () =>
        {
            ChartBridgeAgent.Rules day = R("09:45", "15:00", "15:55");
            DateTime fri = new DateTime(2026, 11, 27, 10, 0, 0), thu = new DateTime(2026, 11, 26, 10, 0, 0), regular = new DateTime(2026, 12, 23, 10, 0, 0);
            Check(Times(ChartBridgeAgent.ForSession(day, fri)) == "13:09/13:10/13:15", "cut: a 13:15 early close: flat 13:10 (close less 5), entries until 13:09 (a minute before the flat): " + Times(ChartBridgeAgent.ForSession(day, fri)));
            Check(Times(ChartBridgeAgent.ForSession(day, thu)) == "12:54/12:55/13:00", "cut: a 13:00 holiday halt: flat 12:55, entries until 12:54: " + Times(ChartBridgeAgent.ForSession(day, thu)));
            Check(object.ReferenceEquals(ChartBridgeAgent.ForSession(day, regular), day), "cut: a full session: the rules as set, the same object");
            Check(day.FlatAt == ChartBridgeAgent.ParseHm("15:55") && day.EntryUntil == ChartBridgeAgent.ParseHm("15:00") && day.EarlyCloseMin == -1, "cut: the rules as set are never changed");
            ChartBridgeAgent.Rules early = R("09:45", "11:30", "12:00");
            Check(object.ReferenceEquals(ChartBridgeAgent.ForSession(early, fri), early), "cut: rules already flat before the close less 5: nothing cut (min of the two, as the engine)");
            ChartBridgeAgent.Rules near = R("09:45", "13:09", "13:12");
            Check(Times(ChartBridgeAgent.ForSession(near, fri)) == "13:09/13:10/13:15", "cut: only the flat earlier (13:12 to 13:10); entryUntil 13:09 already a minute before it stays");
            ChartBridgeAgent.Rules late = R("09:45", "13:05", "15:55");
            Check(Times(ChartBridgeAgent.ForSession(late, fri)) == "13:05/13:10/13:15", "cut: an entryUntil before the new flat less a minute stays (min of the two)");
            ChartBridgeAgent.Rules night = R("18:00", "15:25", "15:55");
            DateTime eve = new DateTime(2026, 11, 26, 20, 0, 0);   // 20:00 the evening before: the session dated 2026-11-27
            Check(Times(ChartBridgeAgent.ForSession(night, eve)) == "13:09/13:10/13:15", "cut: an overnight trader's session is dated the day it ends (20:00 the evening before is 2026-11-27's)");
            Check(ChartBridgeAgent.InWindow(night, eve) && ChartBridgeAgent.InWindow(night, new DateTime(2026, 11, 27, 13, 8, 59)) && !ChartBridgeAgent.InWindow(night, new DateTime(2026, 11, 27, 13, 9, 0)),
                  "cut: entries go up to 13:08:59 and end at 13:09");
            Check(!ChartBridgeAgent.FlatHours(night, new DateTime(2026, 11, 27, 13, 9, 59)) && ChartBridgeAgent.FlatHours(night, new DateTime(2026, 11, 27, 13, 10, 0)) &&
                  ChartBridgeAgent.AtFlatTime(night, new DateTime(2026, 11, 27, 13, 10, 0)), "cut: the flat starts at 13:10:00, the flat time itself");
            Check(ChartBridgeAgent.InWindow(night, new DateTime(2026, 12, 23, 15, 24, 0)) && !ChartBridgeAgent.FlatHours(night, new DateTime(2026, 12, 23, 15, 54, 0)), "cut: a full session keeps 15:25 and 15:55");
            ChartBridgeAgent.Rules gf = ChartBridgeAgent.ForSession(day, new DateTime(2026, 4, 3, 8, 0, 0));
            Check(Times(gf) == "09:09/09:10/09:15" && !ChartBridgeAgent.InWindow(day, new DateTime(2026, 4, 3, 9, 50, 0)) && ChartBridgeAgent.FlatHours(day, new DateTime(2026, 4, 3, 9, 10, 0)),
                  "cut: Good Friday 2026 (09:15): flat 09:10, entries until 09:09, before a 09:45 window opens: no entry that session");
            Check(ChartBridgeAgent.EarlyWords(ChartBridgeAgent.ForSession(day, fri)) == "; cut for the CME early close at 13:15" && ChartBridgeAgent.EarlyWords(day) == "", "cut: its words");
        });

        Part("item 10: an agent on an early close session", () =>
        {
            PropStart("Sim101", false);
            et = new DateTime(2026, 11, 27, 13, 9, 30);
            Advance(500);
            Mode("manrae", "auto");   // Auto set on this trading day (it ends with its trading day)
            int calls = sim.Calls.Count;
            Order none = PlacedOn(sim, Good(NewId()));
            Check(none == null && sim.Calls.Count == calls && AgentReject().Contains("outside agent manrae's entry window (09:45 to 13:09 New York time; cut for the CME early close at 13:15)"),
                  "early close: a plan at 13:09:30 is refused, nothing sent, the cut said: " + AgentReject());
            Check(Regex.IsMatch(M.StripJson(), "\"earlyClose\":\\{\"covered\":true,\"close\":\"13:15\",\"entryUntil\":\"13:09\",\"flatAt\":\"13:10\"\\}") && M.StripJson().Contains("\"flatAt\":\"15:55\""),
                  "early close: the strip says the close and the times in force, beside the rules as set: " + M.StripJson());
            Check(M.DiagJson().Contains("\"earlyClose\":{\"today\":\"13:15\",\"covered\":true,\"calendarTo\":\"2027-12-31\"}") && M.DiagJson().EndsWith(",\"league\":false}"), "early close: /diag says today's close and the calendar's end: " + M.DiagJson());
            et = new DateTime(2026, 11, 27, 13, 8, 0);
            // 0.9.1 (Anthony's rule 3, 2026-12-16: no trades on short days): inside the cut window, the market open, every automated
            // source is refused a new entry all session (the bot, an agent, the copier); his own ticket never is; an exit always goes
            int c0 = sim.Calls.Count;
            Order no = PlacedOn(sim, Good(NewId()));
            Check(no == null && sim.Calls.Count == c0 && AgentReject().Contains(ChartBridgeGroups.ShortDayWords), "0.9.1 rule 3: a short day: a plan at 13:08 (inside the cut window) is refused, nothing sent: " + AgentReject());
            Check(Gate("bot", sim, "MNQ", true) == ChartBridgeGroups.ShortDayWords && Gate("agent:manrae", sim, "MNQ", true) == ChartBridgeGroups.ShortDayWords,
                  "0.9.1 rule 3: the bot and an agent: no new entry on a short day: " + Gate("bot", sim, "MNQ", true));
            Check(!(Gate("copier", sim, "MNQ", false) ?? "").Contains("short day"), "the review of c5068d7 (Anthony: \"Copier keeps copying\"): his copier is never held by it: " + Gate("copier", sim, "MNQ", false));
            ChartBridgeGroups.HandAccepted = true;
            try { Check(!(Gate("agent:manrae", sim, "MNQ", true) ?? "").Contains("short day") && !(Gate("bot", sim, "MNQ", true) ?? "").Contains("short day"), "the review of c5068d7: a Copilot proposal Anthony accepts is never held by it"); }
            finally { ChartBridgeGroups.HandAccepted = false; }
            Check(!(Gate("page", sim, "MNQ", true) ?? "").Contains("short day"), "0.9.1 rule 3: Anthony's own ticket is never held by it: " + Gate("page", sim, "MNQ", true));
            Check(ChartBridgeGroups.ShortDayWhy(new DateTime(2026, 11, 23)) == null && ChartBridgeGroups.ShortDayWhy(new DateTime(2026, 11, 26)) == ChartBridgeGroups.ShortDayWords &&
                  ChartBridgeGroups.ShortDayWhy(new DateTime(2026, 4, 3)) == ChartBridgeGroups.ShortDayWords && (ChartBridgeGroups.ShortDayWhy(new DateTime(2028, 11, 22)) ?? "").Contains("does not reach 2028-11-22"),
                  "0.9.1 rule 3: a full session none; an early close, a holiday halt and Good Friday a short day; a date past the shared calendar never guessed (no entry)");
            Mode("manrae", "copilot");
            string pid = NewId();
            A(Good(pid));
            Check(Proposal().Contains("\"id\":\"" + pid + "\"") && Proposal().Contains("\"state\":\"open\""), "the review of c5068d7: in Copilot a plan on a short day is proposed to Anthony: " + Proposal() + AgentReject());
            P("{\"type\":\"agentAnswer\",\"cid\":\"sd1\",\"agent\":\"manrae\",\"id\":\"" + pid + "\",\"answer\":\"accept\",\"at\":1791467200400}");
            Order acc = Entry(sim);
            Check(acc != null && IsLive(acc) && Proposal().Contains("\"state\":\"accepted\""), "the review of c5068d7: Anthony accepts it: placed on the short day (his own choice): " + Proposal());
            Settle(sim);
            Mode("manrae", "auto");
            Advance(1000);   // one agent pass: the cancelled entry's owner lock clears
            // the early close flat stays the backstop for a position carried in: one put on here with the rule off for the harness only
            ChartBridgeGroups.ShortDayRuleOffForCheck = true;
            Order e;
            try { e = PlacedOn(sim, Good(NewId())); }
            finally { ChartBridgeGroups.ShortDayRuleOffForCheck = false; }
            Check(e != null, "early close: a position to carry (put on with the rule off for the harness): " + AgentReject());
            if (e == null) return;
            Fill(e, 1, 24999);
            Advance(500);
            Check(ChartBridgeGroups.EntryCheck("agent:manrae", sim, "MNQ", false, 1, false, false) == null && ChartBridgeGroups.EntryCheck("bot", sim, "MNQ", false, 1, false, false) == null,
                  "0.9.1 rule 3: an exit of the position always goes on a short day");
            et = new DateTime(2026, 11, 27, 13, 9, 59);
            int c2 = sim.Calls.Count;
            Advance(500);
            Check(sim.Calls.Count == c2, "early close: 13:09:59: nothing yet");
            int statuses = Count(page, "status");
            et = new DateTime(2026, 11, 27, 13, 10, 0);
            Advance(500);
            Check(sim.Calls.Skip(c2).Count(c => c.StartsWith("cancel CB#")) == 2 && Any(page, statuses, "manrae flattened at 13:10 by its rules (the CME early close at 13:15 less 5 minutes)"),
                  "early close: 13:10: its stop and target cancelled first and the flatten said: " + string.Join(" | ", sim.Calls.Skip(c2)));
            Advance(1000);
            Order close;
            lock (sim.Orders) close = sim.Orders.LastOrDefault(o => Regex.IsMatch(o.Name ?? "", "^CB#[0-9a-f]{8} ag:manrae flat$"));
            Check(close != null && close.OrderType == OrderType.Market && close.Quantity == 1, "early close: then closed at market, its size");
            FillFlat(sim, 1);   // the close fills: flat, its trade ended
            // a holiday halt (Thanksgiving 2026, 13:00): flat at 12:55, so nothing is held into the halt
            et = new DateTime(2026, 11, 26, 12, 50, 0);
            Advance(500);
            Mode("manrae", "auto");
            Check(PlacedOn(sim, Good(NewId())) == null && AgentReject().Contains(ChartBridgeGroups.ShortDayWords), "0.9.1 rule 3: a holiday halt is a short day: a plan at 12:50 is refused: " + AgentReject());
            ChartBridgeGroups.ShortDayRuleOffForCheck = true;   // a position to carry into the halt's flat, put on with the rule off for the harness only
            Order t;
            try { t = PlacedOn(sim, Good(NewId())); }
            finally { ChartBridgeGroups.ShortDayRuleOffForCheck = false; }
            Check(t != null, "a holiday halt: a position at 12:50 (the rule off for the harness): " + AgentReject());
            if (t != null)
            {
                Fill(t, 1, 24999);
                Advance(500);
                et = new DateTime(2026, 11, 26, 12, 54, 30);
                Check(PlacedOn(sim, Good(NewId())) == null && AgentReject().Contains("(09:45 to 12:54 New York time; cut for the CME early close at 13:00)"), "a holiday halt: entries end at 12:54: " + AgentReject());
                int c3 = sim.Calls.Count;
                et = new DateTime(2026, 11, 26, 12, 55, 0);
                Advance(2000);
                Check(sim.Calls.Skip(c3).Any(c => c.Contains(" ag:manrae flat ")), "a holiday halt: flattened at 12:55, before the 13:00 halt: " + string.Join(" | ", sim.Calls.Skip(c3)));
                FillFlat(sim, 1);
            }
            et = new DateTime(2026, 12, 23, 13, 10, 0);
            Advance(500);
            Mode("manrae", "auto");
            Check(PlacedOn(sim, Good(NewId())) != null && !M.StripJson().Contains("\"earlyClose\""), "a full session (2026-12-23): a plan at 13:10 is placed as before, no earlyClose on the strip: " + AgentReject());
            Settle(sim);
            et = new DateTime(2028, 11, 24, 10, 0, 0);   // past the shared calendar (its last day 2027-12-31): nothing is cut, and the strip says so
            Advance(500);
            Check(M.StripJson().Contains("\"earlyClose\":{\"covered\":false,\"close\":null,\"entryUntil\":null,\"flatAt\":null}") && M.DiagJson().Contains("\"earlyClose\":{\"today\":null,\"covered\":false"),
                  "early close: a session the shared calendar does not cover: the strip says covered false (nothing cut): " + M.StripJson());
            Mode("manrae", "auto");
            Check(PlacedOn(sim, Good(NewId())) == null && AgentReject().Contains("does not reach 2028-11-24, so a short day cannot be ruled out"), "0.9.1 rule 3: a session the shared calendar does not cover: never guessed a full one, no new entry: " + AgentReject());
            Settle(sim);
            Mode("manrae", "shadow");
        });

        // ------------------------------------------------------------ 11. the runner's expected position
        Part("item 11: the runner's expected position beside the broker's", () =>
        {
            PropStart("Sim101", false);
            Mode("manrae", "auto");
            Check(!M.StripJson().Contains("\"expected\"") && M.DiagJson().Contains("\"expected\":{\"stated\":0,\"mismatched\":0,\"flagged\":0}"), "expected: none stated: the strip has no expected, /diag 0");
            foreach (string[] bad in new[] {
                new[] { "{\"type\":\"expected\",\"account\":\"SIM-B\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1}", "account must be one of agent manrae's seats" },
                new[] { "{\"type\":\"expected\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1}", "account must be one of agent manrae's seats" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"CL\",\"side\":\"long\",\"qty\":1}", "CL is not one of agent manrae's roots" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"up\",\"qty\":1}", "side must be long, short or flat" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"flat\",\"qty\":1}", "qty is 0 exactly when side is flat" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":0}", "qty is 0 exactly when side is flat" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1001}", "qty must be a whole number from 0 to 1000" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1.5}", "qty must be a whole number" },
                new[] { "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1,\"price\":1}", "unknown key \\\"price\\\" in expected" } })
            {
                A(bad[0]);
                Check(AgentReject().Contains(bad[1]), "expected refused (" + bad[1] + "): " + AgentReject());
            }
            int calls = sim.Calls.Count, orders = sim.Orders.Count;
            A("{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"long\",\"qty\":1}");
            string st = M.StripJson();
            Check(Regex.IsMatch(st, "\"expected\":\\[\\{\"account\":\"Sim101\",\"root\":\"MNQ\",\"expected\":1,\"broker\":0,\"match\":false,\"flag\":false,\"since\":[0-9]+,\"at\":[0-9]+\\}\\]"),
                  "expected: long 1 MNQ against the broker's flat: shown, match false, not flagged yet (a fill may be on its way): " + st);
            Advance(3000);
            Check(M.StripJson().Contains("\"match\":false,\"flag\":false"), "expected: 3 s: still not flagged");
            int logs = LogCount();
            Advance(2500);
            Check(M.StripJson().Contains("\"match\":false,\"flag\":true") && M.DiagJson().Contains("\"expected\":{\"stated\":1,\"mismatched\":1,\"flagged\":1}"), "expected: 5 s on: flagged, /diag counts it: " + M.DiagJson());
            Check(Logged("Agent manrae: its runner expects long 1 MNQ on Sim101 and NinjaTrader shows flat (for 5 s): a flag only, nothing is placed, changed or closed") &&
                  FileText("agent-manrae.log").Contains("a flag only"), "expected: one Output and agent-log line when the flag starts");
            Advance(3000);
            int said; lock (NinjaTrader.Code.Output.Lines) said = NinjaTrader.Code.Output.Lines.Count(x => x.Contains("its runner expects long 1 MNQ"));
            Check(said == 1, "expected: said once, not every second: " + said);
            Check(sim.Calls.Count == calls && sim.Orders.Count == orders, "expected: a mismatch never places, changes, cancels or closes anything");
            SetPos(sim, mnq, 1);
            Advance(500);
            Check(M.StripJson().Contains("\"expected\":1,\"broker\":1,\"match\":true,\"flag\":false,\"since\":null") && Logged("Agent manrae: MNQ on Sim101 matches the broker again"), "expected: the broker catches up: match, the flag ends and is said");
            A("{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"NQ\",\"side\":\"flat\",\"qty\":0}");
            A("{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"side\":\"short\",\"qty\":2}");
            st = M.StripJson();
            Check(st.Contains("{\"account\":\"Sim101\",\"root\":\"MNQ\",\"expected\":-2,\"broker\":1,\"match\":false") && st.Contains("{\"account\":\"Sim101\",\"root\":\"NQ\",\"expected\":0,\"broker\":0,\"match\":true") &&
                  st.IndexOf("\"root\":\"MNQ\",\"expected\"") < st.IndexOf("\"root\":\"NQ\",\"expected\""), "expected: each root its own row (a short is negative), the latest kept, in account then root order: " + st);
            // the rate: a runner states many at once (a group's seats); never refused as too many messages
            for (int i = 0; i < 15; i++) M.OnMessage(ac, "{\"type\":\"expected\",\"account\":\"Sim101\",\"root\":\"NQ\",\"side\":\"flat\",\"qty\":0}");
            Check(!AgentReject().Contains("too many agent messages"), "expected: not counted in the 10 a second (it never acts)");
            // on the feed to Legion: the agent's strip as the pages get it
            string core = ChartBridgeLegion.Core("{}", "{}", new[] { M.StripJson() }, "{}");
            Check(core.Contains("\"agents\":[{\"type\":\"agent\",\"agent\":\"manrae\"") && core.Contains("\"expected\":[{\"account\":\"Sim101\""), "expected: on Legion's feed in the agent's strip");
            Check(sim.Calls.Count == calls, "expected: nothing reached NinjaTrader all along");
            // a runner that goes states nothing; a new one states again
            Silent(6000);
            Check(!M.StripJson().Contains("\"expected\"") && M.DiagJson().Contains("\"stated\":0"), "expected: the runner gone (its heartbeat lost): nothing expected is shown");
            Settle(sim);
            Mode("manrae", "shadow");
        });

        // ------------------------------------------------------------ 12. the held list on Legion's feed
        Part("item 12: the held list (bounded, folded, read only)", () =>
        {
            Func<double> was = ChartBridgeLegion.NowMs;
            double t = 1796000000000;
            ChartBridgeLegion.NowMs = () => t;
            try
            {
                ChartBridgeLegion.Clear();
                ChartBridgeLegion.NoteHeld("agent lane1", "SIM-X", "MNQ", 3, "max", "over SIM-X's max of 2 micros");
                t += 1000; ChartBridgeLegion.NoteHeld("agent lane1", "SIM-X", "MNQ", 3, "max", "over SIM-X's max of 2 micros");
                t += 1000; ChartBridgeLegion.NoteHeld("the bot", "SIM-Y", "NQ", 1, "dailyLoss", "SIM-Y reached its daily loss today");
                t += 1000; ChartBridgeLegion.NoteHeld("agent lane1", "SIM-X", "MNQ", 3, "max", "over SIM-X's max of 2 micros");
                string h = ChartBridgeLegion.HeldJson(t);
                Check(h == "[{\"at\":1796000002000,\"last\":1796000002000,\"n\":1,\"who\":\"the bot\",\"account\":\"SIM-Y\",\"root\":\"NQ\",\"qty\":1,\"limit\":\"dailyLoss\",\"why\":\"SIM-Y reached its daily loss today\"}," +
                           "{\"at\":1796000000000,\"last\":1796000003000,\"n\":3,\"who\":\"agent lane1\",\"account\":\"SIM-X\",\"root\":\"MNQ\",\"qty\":3,\"limit\":\"max\",\"why\":\"over SIM-X's max of 2 micros\"}]",
                      "held: the same hold folds into one row (n, first and last time), moved to the newest place: " + h);
                for (int i = 0; i < ChartBridgeLegion.MaxHeld + 10; i++) ChartBridgeLegion.NoteHeld("the bot", "SIM-Y", "NQ", i + 1, "max", "made-up " + i);
                h = ChartBridgeLegion.HeldJson(t);
                Check(Regex.Matches(h, "\"who\"").Count == ChartBridgeLegion.MaxHeld && !h.Contains("SIM-X") && h.Contains("made-up " + (ChartBridgeLegion.MaxHeld + 9)) && !h.Contains("made-up 9\""),
                      "held: at most MaxHeld rows (" + ChartBridgeLegion.MaxHeld + "), the newest kept");
                ChartBridgeLegion.NoteHeld("the bot", "SIM-Y", "NQ", 1, "max", null);
                Check(Regex.Matches(ChartBridgeLegion.HeldJson(t), "\"who\"").Count == ChartBridgeLegion.MaxHeld, "held: a hold with no words is not noted");
                t += 24 * 3600 * 1000.0 + 1;
                Check(ChartBridgeLegion.HeldJson(t) == "[]", "held: a row is kept 24 hours from its last time");
                ChartBridgeLegion.NoteHeld("the copier", "SIM-Z", "MNQ", 2, "daily", "its stop risk $400 is more than SIM-Z's daily room $200");
                string core = ChartBridgeLegion.Core("{}", "{}", new string[0], "{}");
                Check(core.Contains("\"held\":[{\"at\":") && core.Contains("\"who\":\"the copier\"") && ChartBridgeLegion.DiagJson().Contains("\"held\":1"), "held: on Legion's feed, and its count on /diag: " + ChartBridgeLegion.DiagJson());
            }
            finally { ChartBridgeLegion.NowMs = was; ChartBridgeLegion.Clear(); }
        });

        Part("item 12, widened: the firm guards and the day's profit and loss stops on the held list", () =>
        {
            Check(ChartBridgeGroups.FirmWord("Firm X is long on NQ, MNQ, ES and MES (P +1 NQ): a sell on Q would go against it") == "firmDirection" &&
                  ChartBridgeGroups.FirmWord("No new entry on Q: firm X runs on PC-B, not on this PC (PC-A): one PC per firm") == "firmPc" &&
                  ChartBridgeGroups.FirmWord("No new entry by a trader on Q: the firms were not read, so one PC per firm and one direction per firm cannot be checked") == "firmUnknown" &&
                  ChartBridgeGroups.FirmWord("Q has no firm in The Desk's account ledger: no new entry by a trader or the bot there") == "firmUnknown" && ChartBridgeGroups.FirmWord(null) == null,
                  "held: each firm guard's words have their own word");
            prop1 = prop1 ?? Account.All.FirstOrDefault(x => x.Name == "PROP-1"); prop2 = prop2 ?? Account.All.FirstOrDefault(x => x.Name == "PROP-2");
            PropStart("PROP-2", true);
            Mode("manrae", "auto");
            ChartBridgeLegion.Clear();
            // one direction per firm: PROP-1 (same firm) long NQ, the trader's sell on PROP-2
            Firms(true, Here, 0);
            SetPos(prop1, nq, 1);
            int c2 = prop2.Calls.Count;
            A(Sell(NewId(), "MNQ"));
            string h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("is long on NQ, MNQ, ES and MES") && h.Contains("\"who\":\"agent manrae\",\"account\":\"PROP-2\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"firmDirection\",\"why\":\"Firm "),
                  "held: one direction per firm (firmDirection): " + h);
            // the bot's real attempt goes on the list too; Anthony's own ticket never does
            Gate("bot", prop2, "MNQ", false);
            Gate("page", prop2, "ES", false);
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(h.Contains("\"who\":\"the bot\",\"account\":\"PROP-2\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"firmDirection\"") && !h.Contains("\"who\":\"page\"") && !h.Contains("\"root\":\"ES\""),
                  "held: the bot's refused entry is there, Anthony's own ticket is not: " + h);
            SetPos(prop1, nq, 0); Settle(prop1);
            // one PC per firm: the firm runs on another PC
            Firms(true, "MADE-UP-OTHER-PC", 0);
            A(Good(NewId()));
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("one PC per firm") && h.Contains("\"account\":\"PROP-2\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"firmPc\""), "held: one PC per firm (firmPc): " + AgentReject());
            // the firm not known: the reading too old for a trader
            Firms(true, Here, 1e9);
            A(Good(NewId()));
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("cannot be checked") && h.Contains("\"account\":\"PROP-2\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"firmUnknown\""), "held: the firm not known (firmUnknown): " + AgentReject());
            Check(prop2.Calls.Count == c2, "held: nothing reached NinjaTrader");
            DefaultFirms();
            Mode("manrae", "shadow");
            // the day's loss and profit stops: a plan whose own mark is already passed
            DayStopFresh();   // manrae on SIM-E, auto
            ChartBridgeLegion.Clear();
            sime.Items[AccountItem.UnrealizedProfitLoss] = -400;
            A(WithDayLoss(Good(NewId()), "300"));
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("the day's loss stop is reached") && h.Contains("\"account\":\"SIM-E\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"dayLoss\",\"why\":\"the day's loss stop is reached"), "held: the day's loss stop (dayLoss): " + h);
            ChartBridgeAgents.ForgetDayReachedForCheck();
            DayStopFresh();
            sime.Items[AccountItem.UnrealizedProfitLoss] = 400;
            A(WithDayStop(Good(NewId()), "300"));
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("profit stop is reached") && h.Contains("\"account\":\"SIM-E\",\"root\":\"MNQ\",\"qty\":1,\"limit\":\"dayStop\""), "held: the day's profit stop (dayStop): " + AgentReject() + " " + h);
            sime.Items.Remove(AccountItem.UnrealizedProfitLoss);
            Settle(sime);
            ChartBridgeAgents.ForgetDayReachedForCheck();
            Mode("manrae", "shadow");
            ChartBridgeLegion.Clear();
        });

        Part("item 12: an agent's plan over its ceiling or cap goes on the held list once", () =>
        {
            PropStart("Sim101", false);
            ChartBridgeLegion.Clear();
            int calls = sim.Calls.Count;
            A(Plan(NewId(), "MNQ", "buy", "limit", "24999", 41, 8, 16, 600));
            Check(AgentReject().Contains("qty must be a whole number from 1 to") && ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs()) == "[]", "held: in shadow a plan over the ceiling is refused as before and not on the held list");
            Mode("manrae", "auto");
            string id = NewId();
            A(Plan(id, "MNQ", "buy", "limit", "24999", 41, 8, 16, 600));
            string h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(AgentReject().Contains("qty must be a whole number from 1 to") && Regex.IsMatch(h, "^\\[\\{\"at\":[0-9]+,\"last\":[0-9]+,\"n\":1,\"who\":\"agent manrae\",\"account\":\"Sim101\",\"root\":\"MNQ\",\"qty\":41,\"limit\":\"ceiling\",\"why\":\"qty must be a whole number from 1 to"),
                  "held: in auto the refusal is the same words, and the held list has it (limit ceiling): " + h);
            Check(sim.Calls.Count == calls, "held: nothing reached NinjaTrader");
            ChartBridgeOrders.ReadConfig("maxQty.NQ", "1");   // the PC's own cap for NQ (MNQ's is always the agents' own)
            A(Plan(NewId(), "NQ", "buy", "limit", "24999", 2, 8, 16, 600));
            h = ChartBridgeLegion.HeldJson(ChartBridgeLegion.NowMs());
            Check(h.Contains("\"root\":\"NQ\",\"qty\":2,\"limit\":\"cap\",\"why\":\"qty 2 is over the NQ cap of 1"), "held: over the PC's own cap (maxQty in config.txt): limit cap: " + h);
            ChartBridgeOrders.ReadConfig("maxQty.NQ", "5");
            Mode("manrae", "shadow");
            ChartBridgeLegion.Clear();
        });
    }
}
