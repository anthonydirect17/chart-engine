using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using NinjaTrader.Cbi;
using NinjaTrader.Data;
using NinjaTrader.NinjaScript.AddOns;

// ChartBridge 0.8.0, the tick file for more roots (Anthony 2026-12-08, Bot-Lab plan item 13d), run inside BarsHarness (its stand-in
// NinjaTrader, gate and Desk; called after Retired1s):
//   TicksRoots: tickFileRoots (default NQ only, so a PC that sets nothing captures what it did before), the capture gate, each
//     contract its own raw file, cuts and chunks, the chunk's root from its contract, /diag counts per root.
//   TicksQuotes: the bid and ask the side was judged by, in the raw line (u,p,v,s,m,b,a, empty when not known) and the chunk
//     (cols u,p,v,s,b,a, null when not known); a raw line of an earlier release still reads; the sides' counts from the method
//     field, not the last one; the final day's parts carry history's bid and ask the same way (cols u,p,v,s,b,a), never checked.
//     Review D1: all of that only with tickFileQuotes = on; off (the default) chunks and day parts are 0.7.x's u,p,v,s byte for byte.
//   TicksPullPerContract: each contract's final pull, one after another through the gate, one a pass; one that fails never holds
//     the other.
//   TicksOtherLane (review D7, ES never costs NQ data): the other roots' own queue count, disk budget (tickFileOtherMB) and drops,
//     NQ never dropped for them and never flagged by their drops; an other root's refused or old (over 14 days) files pruned.
//   TicksMorningSwitch: tickFileMorning = off: no weekday morning catch-up; the evening window and the weekend stay.
// Made-up prices only; nothing here is market data.
public static partial class BarsHarness
{
    static void FeedRoot(string root, string contract, DateTime etWall, double p, long v, int side, int method, double bid, double ask)
    {
        ChartBridgeTicks.OnTrade(root, contract, 0.25, Ms(EtToUtc(etWall)), p, v, side, method, bid, ask);
    }
    static int TicksInt(string f) { return (int)typeof(ChartBridgeTicks).GetField(f, BindingFlags.NonPublic | BindingFlags.Static).GetValue(null); }
    static int Queued() { return TicksInt("queued") + TicksInt("queuedOther"); }
    static void TicksSet(string f, object v) { typeof(ChartBridgeTicks).GetField(f, BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, v); }
    static string DiagNum(string key) { return Regex.Match(TickDiag(), "\"" + key + "\":([0-9.]+)").Groups[1].Value; }
    // A six-column message (tickFileQuotes = on) as 0.7.x's four: the cols' b and a and each trade's last two values taken out.
    static string FourCols(string json)
    {
        string t = json.Replace(",\"cols\":[\"u\",\"p\",\"v\",\"s\",\"b\",\"a\"],", ",\"cols\":[\"u\",\"p\",\"v\",\"s\"],");
        return Regex.Replace(t, "\\[(-?\\d+),(-?[0-9.Ee+]+),(\\d+),(-?\\d),(-?[0-9.Ee+]+|null),(-?[0-9.Ee+]+|null)\\]", "[$1,$2,$3,$4]");
    }
    static string ByRoot(string root) { return Regex.Match(TickDiag(), "\"" + root + "\":\\{\"written\":[^}]*\\}").Value; }

    static void TicksRoots(string dir)
    {
        // the list: upper case, each once, in the order given; a word not letters and digits left out; empty is NQ only
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.Roots.SequenceEqual(new[] { "NQ" }), "tick roots: NQ only by default (a PC that sets nothing captures what it did before)");
        foreach (var c in new[] {
            new { In = "NQ, ES", Want = new[] { "NQ", "ES" } },
            new { In = " es ,nq,ES", Want = new[] { "ES", "NQ" } },
            new { In = "", Want = new[] { "NQ" } },
            new { In = " , ", Want = new[] { "NQ" } },
            new { In = "N-Q, ES", Want = new[] { "ES" } },
            new { In = "MNQ,MES", Want = new[] { "MNQ", "MES" } } })
        {
            ChartBridgeTicks.ResetConfig();
            Check(ChartBridgeTicks.ReadConfig("tickFileRoots", c.In) && ChartBridgeTicks.Roots.SequenceEqual(c.Want),
                  "tick roots: tickFileRoots = \"" + c.In + "\" is " + string.Join(", ", ChartBridgeTicks.Roots));
        }
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.Roots.SequenceEqual(new[] { "NQ" }), "tick roots: ResetConfig (a config reload) goes back to NQ only");
        Check(ChartBridgeTicks.RootOfContract("ES 12-26") == "ES" && ChartBridgeTicks.RootOfContract("NQ 03-27") == "NQ" && ChartBridgeTicks.RootOfContract("mes 12-26") == "MES" &&
              ChartBridgeTicks.RootOfContract("") == "" && ChartBridgeTicks.RootOfContract(null) == "",
              "tick roots: a contract's root is the first word of NinjaTrader's name");
        Check(ChartBridgeTicks.ContractOfKey("2026-10-06 ES 12-26") == "ES 12-26", "tick roots: the contract of a key");

        // the gate with the default list: ES is not captured, NQ is
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
        TickFresh(dir);
        FeedRoot("ES", "ES 12-26", W(2026, 10, 6, 9, 30), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
        Check(Queued() == 0, "tick roots: with no tickFileRoots line an ES trade is not captured (as before)");
        FeedRoot("NQ", "NQ 12-26", W(2026, 10, 6, 9, 30), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
        Check(Queued() == 1, "tick roots: an NQ trade is");
        ChartBridgeTicks.WriteOnce();

        // tickFileRoots = NQ, ES: both captured, each contract its own files; MNQ still not
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ, ES");
        Desk desk = new Desk();
        string urlWas = ChartBridgeConfig.DeskUrl;
        ChartBridgeConfig.DeskUrl = desk.Url;
        try
        {
            for (int i = 0; i < 4; i++) FeedRoot("NQ", "NQ 12-26", W(2026, 10, 6, 9, 30).AddSeconds(i), 25000 + i * 0.25, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            for (int i = 0; i < 3; i++) FeedRoot("ES", "ES 12-26", W(2026, 10, 6, 9, 30).AddSeconds(i), 6000 + i * 0.25, 2, -1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot("MNQ", "MNQ 12-26", W(2026, 10, 6, 9, 31), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot(null, null, W(2026, 10, 6, 9, 31), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(Queued() == 7, "tick roots: NQ and ES captured, MNQ (not in the list) and a trade with no root not: " + Queued());
            Check(ChartBridgeTicks.WriteOnce() == 7, "tick roots: 7 trades written");
            string nqRaw = Path.Combine(TicksDir(dir), "2026-10-06_NQ_12-26.raw"), esRaw = Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.raw");
            Check(File.Exists(nqRaw) && File.Exists(esRaw) && File.ReadAllLines(nqRaw).Length == 4 && File.ReadAllLines(esRaw).Length == 3 &&
                  !File.Exists(Path.Combine(TicksDir(dir), "2026-10-06_MNQ_12-26.raw")),
                  "tick roots: each contract its own raw file, keyed by session and contract");
            string[] esState = File.ReadAllLines(Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.state"));
            Check(esState.Contains("contract ES 12-26") && esState.Contains("session 2026-10-06"), "tick roots: the ES state file names its contract and session");
            Check(ChartBridgeTicks.CutOnce() == 2, "tick roots: one cut for each contract");
            string es1 = ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 1), nq1 = ChartBridgeTicks.ChunkJson("2026-10-06 NQ 12-26", 1);
            Check(es1 != null && es1.Contains("\"root\":\"ES\",\"contract\":\"ES 12-26\",\"tick\":0.25,\"session\":\"2026-10-06\"") && Field1s(es1, "count") == "3" && Field1s(es1, "volume") == "6",
                  "tick roots: the ES chunk's root comes from its contract: " + (es1 ?? "null").Substring(0, Math.Min(200, (es1 ?? "null").Length)));
            Check(nq1 != null && nq1.Contains("\"root\":\"NQ\",\"contract\":\"NQ 12-26\"") && Field1s(nq1, "count") == "4", "tick roots: the NQ chunk says NQ, as before");
            Check(Field1s(es1, "run") != Field1s(nq1, "run"), "tick roots: each file its own run");
            Check(ChartBridgeTicks.SendChunks(null) == 2 && desk.AllTicks().Count(b => b.StartsWith("/api/ticks/chunk ")) == 2 &&
                  desk.AllTicks().Any(b => b.Contains("\"root\":\"ES\",\"contract\":\"ES 12-26\"")) && desk.AllTicks().Any(b => b.Contains("\"root\":\"NQ\",\"contract\":\"NQ 12-26\"")),
                  "tick roots: both chunks go to /api/ticks/chunk");
            // /diag: the list, the morning switch and the counts per root
            string d = TickDiag();
            Check(d.Contains("\"roots\":[\"NQ\",\"ES\"],\"morning\":true,"), "tick roots: /diag lists the roots and the morning switch: " + d.Substring(0, Math.Min(400, d.Length)));
            Check(ByRoot("ES").StartsWith("\"ES\":{\"written\":3,\"files\":1,\"bytes\":" + new FileInfo(esRaw).Length + ",\"chunks\":1,\"sent\":1,\"days\":0,\"packed\":0}") &&
                  ByRoot("NQ").StartsWith("\"NQ\":{\"written\":4,\"files\":1,") && ByRoot("NQ").Contains("\"chunks\":1,\"sent\":1,") && ByRoot("MNQ") == "",
                  "tick roots: /diag byRoot counts each root: " + ByRoot("ES") + " " + ByRoot("NQ"));
            Check(d.Contains("\"lastSent\":{\"ES 12-26\":\"2026-10-06 #1\",\"NQ 12-26\":\"2026-10-06 #1\"}"), "tick roots: lastSent per contract");
            // ES taken out of the list later: its files stay, its trades are no longer captured, /diag still counts what is there
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ");
            FeedRoot("ES", "ES 12-26", W(2026, 10, 6, 9, 40), 6001, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(Queued() == 0 && ByRoot("ES").Contains("\"files\":1,") && TickDiag().Contains("\"roots\":[\"NQ\"],"),
                  "tick roots: a root taken out of the list is no longer captured; its files stay and /diag still counts them: " + ByRoot("ES"));
        }
        finally { desk.Stop(); ChartBridgeConfig.DeskUrl = urlWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }

    static void TicksQuotes(string dir)
    {
        // the side tagger gives the quote it judged by, and none when it had none or it was stale
        DateTime t0 = new DateTime(2026, 10, 6, 9, 30, 0);
        LiveSideTagger tg = new LiveSideTagger();
        int m, cat; double qb, qa;
        int s0 = tg.Tag(25000, t0, double.NaN, double.NaN, out m, out cat, out qb, out qa);
        Check(double.IsNaN(qb) && double.IsNaN(qa) && m != ChartBridgeSides.BidAsk, "tick quotes: no quote seen yet: no bid or ask");
        tg.NoteQuote(true, 24999.75, t0); tg.NoteQuote(false, 25000, t0);
        int s1 = tg.Tag(25000, t0.AddMilliseconds(5), double.NaN, double.NaN, out m, out cat, out qb, out qa);
        Check(qb == 24999.75 && qa == 25000 && m == ChartBridgeSides.BidAsk && s1 == 1, "tick quotes: the bid and ask the side was judged by (a buy at the ask): " + qb + " " + qa);
        int m6; int s6 = tg.Tag(25000, t0.AddMilliseconds(6), double.NaN, double.NaN, out m6);
        Check(s6 == 1 && m6 == ChartBridgeSides.BidAsk, "tick quotes: the older Tag gives the same side");
        tg.Tag(25000, t0.AddSeconds(61), double.NaN, double.NaN, out m, out cat, out qb, out qa);
        Check(double.IsNaN(qb) && double.IsNaN(qa) && m != ChartBridgeSides.BidAsk, "tick quotes: a quote older than a minute is not used: no bid or ask");
        tg.NoteQuote(true, 25000.25, t0.AddSeconds(62));
        tg.Tag(25000.5, t0.AddSeconds(62).AddMilliseconds(1), double.NaN, double.NaN, out m, out cat, out qb, out qa);
        Check(double.IsNaN(qb) && double.IsNaN(qa), "tick quotes: a fresh bid with a stale ask is no quote: neither written");

        // the raw line: u,p,v,s,m,b,a; empty when not known
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("tickFileRoots", "ES, NQ");
        try
        {
            DateTime w0 = W(2026, 10, 6, 9, 30);
            FeedRoot("ES", "ES 12-26", w0, 6000.25, 3, 1, ChartBridgeSides.BidAsk, 6000, 6000.25);
            FeedRoot("ES", "ES 12-26", w0.AddSeconds(1), 6000, 1, -1, ChartBridgeSides.TickRule, double.NaN, double.NaN);
            FeedRoot("ES", "ES 12-26", w0.AddSeconds(2), 6000.5, 2, 1, ChartBridgeSides.TickRule, 6000.25, 6000.5);   // a tick rule side beside a quote
            FeedRoot("ES", "ES 12-26", w0.AddSeconds(3), 6000.5, 1, 0, ChartBridgeSides.None, 0, -1);                 // nothing usable: not known
            ChartBridgeTicks.WriteOnce();
            string esRaw = Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.raw");
            string[] lines = File.ReadAllLines(esRaw);
            long u0 = Ms(EtToUtc(w0));
            Check(lines.Length == 4 && lines[0] == u0 + ",6000.25,3,1,2,6000,6000.25" && lines[1] == (u0 + 1000) + ",6000,1,-1,3,," &&
                  lines[2] == (u0 + 2000) + ",6000.5,2,1,3,6000.25,6000.5" && lines[3] == (u0 + 3000) + ",6000.5,1,0,0,,",
                  "tick quotes: the raw line is u,p,v,s,m,b,a, b and a empty when not known: " + string.Join(" | ", lines));
            // a line of an earlier release (u,p,v,s,m) in the same file still reads, with no bid or ask
            File.AppendAllText(esRaw, (u0 + 4000) + ",6000.75,4,1,2\n");
            TickRec tr;
            Check(ChartBridgeTicks.ParseLine((u0 + 4000) + ",6000.75,4,1,2", "ES 12-26", out tr) && tr.V == 4 && double.IsNaN(tr.B) && double.IsNaN(tr.A),
                  "tick quotes: a five-field line of an earlier release reads, no bid or ask");
            Check(ChartBridgeTicks.ParseLine(u0 + ",6000.25,3,1,2,6000,6000.25", "ES 12-26", out tr) && tr.B == 6000 && tr.A == 6000.25 && tr.M == 2,
                  "tick quotes: a seven-field line reads its bid and ask");
            Check(ChartBridgeTicks.ParseLine(u0 + ",6000.25,3,1,2,,", "ES 12-26", out tr) && double.IsNaN(tr.B) && double.IsNaN(tr.A), "tick quotes: empty bid and ask read as not known");
            Check(ChartBridgeTicks.ParseLine(u0 + ",6000.25,3,1,2,x,0", "ES 12-26", out tr) && tr.P == 6000.25 && double.IsNaN(tr.B) && double.IsNaN(tr.A),
                  "tick quotes: an unreadable bid or ask is not known; the trade still counts");
            Check(!ChartBridgeTicks.ParseLine(u0 + ",6000.25,3,1,2,6000", "ES 12-26", out tr) && !ChartBridgeTicks.ParseLine(u0 + ",6000.25,3,1", "ES 12-26", out tr),
                  "tick quotes: a line of six or four fields is not a trade");
            // review D1: tickFileQuotes off (the default): the chunk is 0.7.x's four columns, byte for byte; the raw keeps b and a
            Check(!ChartBridgeTicks.Quotes && TickDiag().Contains("\"quotes\":false"), "tick quotes: tickFileQuotes is off by default (/diag says so)");
            Check(ChartBridgeTicks.CutOnce() == 1, "tick quotes: one cut");
            string c0 = ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 1);
            string want0 = "\"cols\":[\"u\",\"p\",\"v\",\"s\"],\"ticks\":[[" + u0 + ",6000.25,3,1],[" + (u0 + 1000) + ",6000,1,-1],[" + (u0 + 2000) + ",6000.5,2,1],[" +
                           (u0 + 3000) + ",6000.5,1,0],[" + (u0 + 4000) + ",6000.75,4,1]]}";
            Check(c0 != null && c0.EndsWith(want0) && !c0.Contains("null") && !c0.Contains("\"b\"") && File.ReadAllLines(esRaw)[0].EndsWith(",6000,6000.25"),
                  "tick quotes: off: the chunk's cols are u,p,v,s and each trade four values (0.7.x's form); the raw line keeps b and a: " + c0);
            foreach (string v in new[] { "on", "true", "1", "ON" })
            {
                ChartBridgeTicks.ReadConfig("tickFileQuotes", "off");
                Check(ChartBridgeTicks.ReadConfig("tickFileQuotes", v) && ChartBridgeTicks.Quotes, "tick quotes: tickFileQuotes = " + v + " turns it on");
            }
            ChartBridgeTicks.ReadConfig("tickFileQuotes", "maybe");
            Check(ChartBridgeTicks.Quotes && TickDiag().Contains("\"quotes\":true"), "tick quotes: a value that is not on or off changes nothing; /diag says on");
            // on: the chunk: cols u,p,v,s,b,a, null when not known; the sides' counts read the method field (the fifth), not the last
            string c1 = ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 1);
            Check(c1 != null && FourCols(c1) == c0, "tick quotes: the six-column chunk less b and a is the four-column one byte for byte (the same chunk either way but the quotes)");
            string want = "\"cols\":[\"u\",\"p\",\"v\",\"s\",\"b\",\"a\"],\"ticks\":[[" + u0 + ",6000.25,3,1,6000,6000.25],[" + (u0 + 1000) + ",6000,1,-1,null,null],[" +
                          (u0 + 2000) + ",6000.5,2,1,6000.25,6000.5],[" + (u0 + 3000) + ",6000.5,1,0,null,null],[" + (u0 + 4000) + ",6000.75,4,1,null,null]]}";
            Check(c1 != null && c1.EndsWith(want), "tick quotes: the chunk's cols are u,p,v,s,b,a and each trade its bid and ask or null: " + c1);
            Check(c1 != null && c1.Contains("\"count\":5,\"volume\":11,") && c1.Contains("\"sides\":{\"bidAsk\":2,\"tickRule\":2,\"none\":1}"),
                  "tick quotes: the chunk's side counts come from each line's method, with the bid and ask after it (and from an old line too): " + c1);
            Check(c1 == ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 1), "tick quotes: the chunk read again is the same");
            // the final day's parts carry history's bid and ask (null when not known), their root from the contract; the check never
            // reads b or a: the same trades with other quotes, or none, give the same check
            TickDayBuild hist = new TickDayBuild();
            foreach (long du in new long[] { 0, 1000, 2000, 3000, 4000 })
                hist.Ticks.Add(new TickRec { U = u0 + du, P = 6000.5, V = du == 0 ? 3 : du == 2000 ? 2 : du == 4000 ? 4 : 1, S = 1, M = ChartBridgeSides.BidAsk,
                                             B = du == 3000 ? double.NaN : 6000.25, A = du == 3000 ? double.NaN : du == 4000 ? 0 : 6000.5, Contract = "ES 12-26" });
            hist.BidAsk = 5;
            List<TickRec> liveEs = ChartBridgeTicks.ReadAllLive("2026-10-06 ES 12-26");
            TickCheckResult chkQ = TickCheck.Compare(liveEs, hist.Ticks), chkNoQ = TickCheck.Compare(liveEs, hist.Ticks.Select(x => { x.B = double.NaN; x.A = double.NaN; return x; }).ToList());
            Check(chkQ.Status == chkNoQ.Status && chkQ.HistTicks == chkNoQ.HistTicks && chkQ.SecondsHistShort == chkNoQ.SecondsHistShort && chkQ.SecondsLiveMissed == chkNoQ.SecondsLiveMissed,
                  "tick quotes: the history check never reads b or a (the same trades with or without quotes: the same check): " + chkQ.Status + " " + chkNoQ.Status);
            TickCheckResult chk = ChartBridgeTicks.FinishDay("2026-10-06 ES 12-26", hist);
            string[] parts = File.ReadAllLines(Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.day.jsonl"));
            // review D1: off, the same day's parts are 0.7.x's four columns, byte for byte the six less b and a
            List<string> on1 = ChartBridgeTicks.DayParts("2026-10-06 ES 12-26", hist, chk, "0123456789ab");
            ChartBridgeTicks.ReadConfig("tickFileQuotes", "off");
            List<string> off1 = ChartBridgeTicks.DayParts("2026-10-06 ES 12-26", hist, chk, "0123456789ab");
            Check(off1.Count == 1 && off1[0].Contains("\"cols\":[\"u\",\"p\",\"v\",\"s\"],\"ticks\":[[" + u0 + ",6000.5,3,1],") && !off1[0].Contains("null]") &&
                  off1[0].EndsWith("[" + (u0 + 4000) + ",6000.5,4,1]],\"complete\":true}") && FourCols(on1[0]) == off1[0],
                  "tick quotes: off: the day's parts are 0.7.x's four columns, byte for byte the six less b and a: " + off1[0]);
            ChartBridgeTicks.ReadConfig("tickFileQuotes", "on");
            Check(chk.Passed && parts.Length == 1 && parts[0].Contains("\"root\":\"ES\",\"contract\":\"ES 12-26\"") &&
                  parts[0].Contains("\"cols\":[\"u\",\"p\",\"v\",\"s\",\"b\",\"a\"],\"ticks\":[[" + u0 + ",6000.5,3,1,6000.25,6000.5],") &&
                  parts[0].Contains("[" + (u0 + 3000) + ",6000.5,1,1,null,null],[" + (u0 + 4000) + ",6000.5,4,1,6000.25,null]],\"complete\":true}"),
                  "tick quotes: the final day's parts carry history's bid and ask (cols u,p,v,s,b,a, null when not known), their root from the contract: " + chk.Status + " " + (parts.Length > 0 ? parts[0] : ""));
            Check(ByRoot("ES").Contains("\"days\":1,\"packed\":0}"), "tick quotes: /diag byRoot counts the ES day: " + ByRoot("ES"));
        }
        finally { ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }

    static void TicksPullPerContract(string dir)
    {
        DateTime now = EtToUtc(W(2026, 10, 6, 17, 6));
        Desk desk = Fresh(dir, "NQ", now);
        Func<BarsRequest, Bars> answerWas = answerTicks;
        try
        {
            TickFresh(dir);
            typeof(ChartBridgeTicks).GetMethod("LoadDays", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);   // no day done from an earlier case
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ, ES");
            ChartBridgeTicks.ReadConfig("tickFileQuotes", "on");   // the day's bid and ask (review D1: off by default)
            List<DateTime> walls = new List<DateTime>();
            for (int i = 0; i < 40; i++) walls.Add(W(2026, 10, 6, 9, 30).AddSeconds(i * 7).AddMilliseconds(120));
            foreach (DateTime w in walls)
            {
                FeedRoot("NQ", "NQ 12-26", w, 25000, 1, 1, ChartBridgeSides.BidAsk, 24999.75, 25000);
                FeedRoot("ES", "ES 12-26", w, 6000, 2, 1, ChartBridgeSides.BidAsk, 5999.75, 6000);
            }
            ChartBridgeTicks.WriteOnce();
            bool esEmpty = true;
            answerTicks = r =>
            {
                bool es = r.Instrument.FullName.StartsWith("ES");
                Bars b = new Bars();
                if (es && esEmpty) return b;
                foreach (DateTime w in walls) { b.Add(NtOf(w), es ? 6000 : 25000, es ? 6000 : 25000, es ? 6000 : 25000, es ? 6000 : 25000, es ? 2 : 1); b.Bids.Add(es && w == walls[1] ? 0 : es ? 5999.75 : 24999.75); b.Asks.Add(es ? 6000 : 25000); }
                return b;
            };
            Check(ChartBridgeTicks.DaysToPull(now).SequenceEqual(new[] { "2026-10-06 ES 12-26", "2026-10-06 NQ 12-26" }), "tick pull per contract: both contracts' closed sessions are due, oldest key first");
            // ES first (its key sorts first); NinjaTrader has nothing for it: it waits 15 minutes, NQ is not held
            int m0 = MadeCount();
            Check(ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 1 && TicksMade(m0)[0].Instrument.FullName == "ES 12-26" &&
                  TickDiag().Contains("\"lastError\":\"2026-10-06 ES 12-26: NinjaTrader has no trades for it\""),
                  "tick pull per contract: one request a pass, ES first; nothing for it: tried again later");
            m0 = MadeCount();
            Check(ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 1 && TicksMade(m0)[0].Instrument.FullName == "NQ 12-26" && Lines(dir, "ticks/tickdays.txt").Contains("2026-10-06 NQ 12-26\texact\t0\t0\t2"),
                  "tick pull per contract: the next pass pulls NQ through the gate, its day exact; ES waiting does not hold it");
            m0 = MadeCount();
            Check(!ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 0, "tick pull per contract: then nothing is due until ES's 15 minutes pass");
            // 15 minutes later: ES again, with history now
            esEmpty = false;
            DateTime later = now.AddMinutes(16);
            ChartBridgeBars.UtcNow = () => later;
            m0 = MadeCount();
            List<BarsRequest> asked;
            Check(ChartBridgeTicks.PlanDay(null) && (asked = TicksMade(m0)).Count == 1 && asked[0].Instrument.FullName == "ES 12-26" && IsSession(asked[0], D(2026, 10, 6)) &&
                  Lines(dir, "ticks/tickdays.txt").Contains("2026-10-06 ES 12-26\texact\t0\t0\t2"),
                  "tick pull per contract: ES pulled from the session's open to its close, its own check against its own live capture: exact");
            string esDay = File.ReadAllText(Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.day.jsonl"));
            string nqDay = File.ReadAllText(Path.Combine(TicksDir(dir), "2026-10-06_NQ_12-26.day.jsonl"));
            Check(esDay.Contains("\"root\":\"ES\",\"contract\":\"ES 12-26\"") && esDay.Contains("\"setTicks\":40,\"setVolume\":80,") && nqDay.Contains("\"root\":\"NQ\",\"contract\":\"NQ 12-26\"") && nqDay.Contains("\"setVolume\":40,"),
                  "tick pull per contract: each day file its own contract, root and trades");
            Check(esDay.Contains("\"cols\":[\"u\",\"p\",\"v\",\"s\",\"b\",\"a\"],\"ticks\":[[" + Ms(EtToUtc(walls[0])) + ",6000,2,1,5999.75,6000],[" + Ms(EtToUtc(walls[1])) + ",6000,2,") &&
                  Regex.IsMatch(esDay, "\\[" + Ms(EtToUtc(walls[1])) + ",6000,2,-?[01],null,6000\\]") && nqDay.Contains(",25000,1,1,24999.75,25000]"),
                  "tick pull per contract: the day carries NinjaTrader's stored bid and ask of each trade from BuildTickDay (null for a bid not stored)");
            m0 = MadeCount();
            Check(!ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 0 && DayStateNow() == "\"idle\"", "tick pull per contract: both done, nothing more asked");
            // the day parts go to The Desk in the evening window, each its own
            Check(ChartBridgeTicks.SendDays(null) == 2 && desk.AllTicks().Count(b => b.StartsWith("/api/ticks/day ") && b.Contains("\"root\":\"ES\"")) == 1 &&
                  desk.AllTicks().Count(b => b.StartsWith("/api/ticks/day ") && b.Contains("\"root\":\"NQ\"")) == 1,
                  "tick pull per contract: each day goes to /api/ticks/day");
            Check(ByRoot("ES").Contains("\"days\":1,") && ByRoot("NQ").Contains("\"days\":1,"), "tick pull per contract: /diag counts a day for each root");
        }
        finally { answerTicks = answerWas; desk.Stop(); ChartBridgeTicks.Stop(); ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }

    static void TicksMorningSwitch(string dir)
    {
        // pure: the switch, its values, the windows and the wait text
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.Morning, "tick morning switch: on by default (as before)");
        DateTime wed0840 = W(2026, 10, 7, 8, 40), wed1620 = W(2026, 10, 7, 16, 20), sat0840 = W(2026, 10, 10, 8, 40), mon0030 = W(2026, 10, 12, 0, 30);
        Check(ChartBridgeTicks.InDayStartWindow(wed0840) && ChartBridgeTicks.InDayStartWindow(mon0030), "tick morning switch: on: a weekday morning may start a final pull");
        foreach (string off in new[] { "off", "OFF", "false", "0" })
        {
            ChartBridgeTicks.ResetConfig();
            Check(ChartBridgeTicks.ReadConfig("tickFileMorning", off) && !ChartBridgeTicks.Morning, "tick morning switch: tickFileMorning = " + off + " turns it off");
        }
        Check(!ChartBridgeTicks.InDayStartWindow(wed0840) && !ChartBridgeTicks.InDayStartWindow(mon0030) && !ChartBridgeTicks.InDayStartWindow(W(2026, 10, 7, 9, 14)),
              "tick morning switch: off: no weekday morning starts a final pull");
        Check(ChartBridgeTicks.InDayStartWindow(wed1620) && ChartBridgeTicks.InDayStartWindow(sat0840) && !ChartBridgeTicks.InDayStartWindow(W(2026, 10, 7, 12, 0)),
              "tick morning switch: off: the evening window and the weekend stay; trading hours never");
        Check(ChartBridgeTicks.InMorningWindow(wed0840), "tick morning switch: the morning window itself is unchanged (only its use for the pull is off)");
        Check(ChartBridgeTicks.InPackAskWindow(wed0840), "tick morning switch: the packed ask (a post to The Desk, never a NinjaTrader request) keeps its windows");
        Check(ChartBridgeTicks.DayWaitText == "waiting: the final pull goes 16:15 to 17:50 ET on weekdays and on the weekend (tickFileMorning = off: no weekday morning catch-up)",
              "tick morning switch: dayState says when the next pull can go: " + ChartBridgeTicks.DayWaitText);
        ChartBridgeTicks.ReadConfig("tickFileMorning", "maybe");
        Check(!ChartBridgeTicks.Morning, "tick morning switch: a value that is not on or off changes nothing");
        ChartBridgeTicks.ReadConfig("tickFileMorning", "on");
        Check(ChartBridgeTicks.Morning && ChartBridgeTicks.DayWaitText.Contains("before 09:15 ET on weekday mornings"), "tick morning switch: on again");
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.Morning, "tick morning switch: ResetConfig (a config reload) turns it back on");

        // through PlanDay: off, Wednesday 08:40 with yesterday's session not done: nothing asked; 16:20 the same day pulls it
        DateTime wedUtc = EtToUtc(wed0840);
        Desk desk = Fresh(dir, "NQ", wedUtc);
        string doneLine = "2026-10-06 NQ 12-26\texact\t0\t0\t2";
        try
        {
            TickMorningSetup(dir, wedUtc);
            ChartBridgeTicks.ReadConfig("tickFileMorning", "off");
            int m0 = MadeCount();
            Check(!ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 0 && !Lines(dir, "ticks/tickdays.txt").Any() && DayStateNow() == "\"" + ChartBridgeTicks.DayWaitText + "\"",
                  "tick morning switch: off: a weekday 08:40 asks NinjaTrader nothing, dayState says why: " + DayStateNow());
            Check(TickDiag().Contains("\"morning\":false,"), "tick morning switch: /diag says it is off");
            ChartBridgeBars.UtcNow = () => EtToUtc(wed1620);
            m0 = MadeCount();
            Check(ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 1 && Lines(dir, "ticks/tickdays.txt").Contains(doneLine), "tick morning switch: off: the same day goes in the evening window");
            // on (the default): the same morning pulls, as before
            TickMorningSetup(dir, wedUtc);
            m0 = MadeCount();
            Check(ChartBridgeTicks.PlanDay(null) && TicksMade(m0).Count == 1 && Lines(dir, "ticks/tickdays.txt").Contains(doneLine), "tick morning switch: on (no line): the weekday morning catch-up as before");
            // switched off while a morning pull waits at the gate: it never goes out (the gate asks MayStart as it sends)
            TickMorningSetup(dir, wedUtc);
            BarsRequest.AutoAnswer = AnswerLikeNt;
            int calls = 0;
            ChartBridgeBars.UtcNow = () => { if (System.Threading.Interlocked.Increment(ref calls) == 2) ChartBridgeTicks.ReadConfig("tickFileMorning", "off"); return wedUtc; };
            m0 = MadeCount();
            ChartBridgeTicks.PlanDay(null);
            Check(TicksMade(m0).Count == 0 && !Lines(dir, "ticks/tickdays.txt").Any() && !TickDiag().Contains("\"lastError\":\"2026-10-06"),
                  "tick morning switch: turned off before the gate sends a morning pull: nothing goes out, not counted as a try: " + DayStateNow());
        }
        finally { desk.Stop(); ChartBridgeTicks.Stop(); ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }

    static void TicksOtherLane(string dir)
    {
        // the settings: tickFileOtherMB (at least 16, default 512), the budget at most half of tickFileMaxMB
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.OtherMaxBytes == 512L * 1048576 && ChartBridgeTicks.OtherBudget == 512L * 1048576 && ChartBridgeTicks.OtherKeepDays == 14 && ChartBridgeTicks.OtherQueueMax == 100000,
              "tick other lane: the other roots' budget is 512 MB by default (inside tickFileMaxMB's 2048), their queue 100,000, 14 days kept");
        ChartBridgeTicks.ReadConfig("tickFileOtherMB", "8");
        Check(ChartBridgeTicks.OtherMaxBytes == 512L * 1048576, "tick other lane: tickFileOtherMB under 16 is not taken");
        ChartBridgeTicks.ReadConfig("tickFileOtherMB", "100"); ChartBridgeTicks.ReadConfig("tickFileMaxMB", "64");
        Check(ChartBridgeTicks.OtherBudget == 32L * 1048576, "tick other lane: the budget is at most half of tickFileMaxMB");
        ChartBridgeTicks.ResetConfig();

        DateTime w0 = W(2026, 10, 6, 9, 30);
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 5, 17, 30));   // started before the session opened: no restart gap
        TickFresh(dir);
        int qmWas = ChartBridgeTicks.QueueMax, oqWas = ChartBridgeTicks.OtherQueueMax;
        try
        {
            // 1. the queue: ES fills its own count; NQ still has all of QueueMax
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ, ES");
            ChartBridgeTicks.QueueMax = 5; ChartBridgeTicks.OtherQueueMax = 3;
            for (int i = 0; i < 5; i++) FeedRoot("ES", "ES 12-26", w0.AddSeconds(i), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            for (int i = 0; i < 5; i++) FeedRoot("NQ", "NQ 12-26", w0.AddSeconds(i), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(TicksInt("queuedOther") == 3 && TicksInt("queued") == 5 && DiagNum("droppedQueueOther") == "2" && DiagNum("droppedQueue") == "2" && DiagNum("queue") == "8",
                  "tick other lane: a burst of ES fills only its own queue count (2 ES dropped); every NQ trade still queued: " + TickDiag().Substring(0, 200));
            FeedRoot("NQ", "NQ 12-26", w0.AddSeconds(9), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(TicksInt("queued") == 5 && DiagNum("droppedQueue") == "3" && DiagNum("droppedQueueOther") == "2", "tick other lane: NQ over its own QueueMax drops its own, as before");
            ChartBridgeTicks.QueueMax = qmWas; ChartBridgeTicks.OtherQueueMax = oqWas;
            Check(ChartBridgeTicks.WriteOnce() == 8 && TicksInt("queued") == 0 && TicksInt("queuedOther") == 0, "tick other lane: the writer takes both, each count back to 0");
            // their drops go to their own files: NQ's chunk carries NQ's lost trade only, ES's its two; a feed drop flags both
            Check(ChartBridgeTicks.CutOnce() == 2, "tick other lane: one cut each");
            string nq1 = ChartBridgeTicks.ChunkJson("2026-10-06 NQ 12-26", 1), es1 = ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 1);
            Check(Field1s(nq1, "lost") == "1" && Field1s(nq1, "gaps") == "0" && Field1s(es1, "lost") == "2",
                  "tick other lane: an ES drop is never an NQ gap (NQ lost " + Field1s(nq1, "lost") + ", gaps " + Field1s(nq1, "gaps") + "; ES lost " + Field1s(es1, "lost") + ")");
            ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
            ChartBridgeTicks.NoteFeedDrop();
            FeedRoot("NQ", "NQ 12-26", w0.AddMinutes(31), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot("ES", "ES 12-26", w0.AddMinutes(31), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            ChartBridgeTicks.WriteOnce(); ChartBridgeTicks.CutOnce();
            Check(Field1s(ChartBridgeTicks.ChunkJson("2026-10-06 NQ 12-26", 2), "gaps") == "1" && Field1s(ChartBridgeTicks.ChunkJson("2026-10-06 ES 12-26", 2), "gaps") == "1" &&
                  Field1s(ChartBridgeTicks.ChunkJson("2026-10-06 NQ 12-26", 2), "lost") == "0",
                  "tick other lane: a feed drop flags every root's files; no ES loss on NQ's");

            // 2. the disk: each lane against its own budget
            ChartBridgeTicks.ReadConfig("tickFileMaxMB", "64"); ChartBridgeTicks.ReadConfig("tickFileOtherMB", "16");
            long mb = 1048576;
            typeof(ChartBridgeTicks).GetMethod("RecountDisk", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            long realOther = (long)typeof(ChartBridgeTicks).GetField("otherBytes", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Check(realOther > 0 && realOther == Directory.GetFiles(TicksDir(dir), "*_ES_*").Sum(f => new FileInfo(f).Length),
                  "tick other lane: the folder's count knows the other roots' bytes by their files' names: " + realOther);
            Check(ChartBridgeTicks.RootOfFile("2026-10-06_ES_12-26.raw") == "ES" && ChartBridgeTicks.RootOfFile("2026-10-06_NQ_12-26.day.jsonl") == "NQ" && ChartBridgeTicks.RootOfFile("tickdays.txt") == null,
                  "tick other lane: a file's root from its name; the folder's own files have none");
            // ES over its 16 MB: ES dropped, NQ written
            TicksSet("otherBytes", 16 * mb + 1); TicksSet("diskBytes", 16 * mb + 1 + 1000);
            FeedRoot("NQ", "NQ 12-26", w0.AddMinutes(40), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot("ES", "ES 12-26", w0.AddMinutes(40), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            long dd0 = long.Parse(DiagNum("droppedDisk"));
            Check(ChartBridgeTicks.WriteOnce() == 1 && DiagNum("droppedDiskOther") == "1" && long.Parse(DiagNum("droppedDisk")) == dd0 + 1 &&
                  File.ReadAllLines(Path.Combine(TicksDir(dir), "2026-10-06_NQ_12-26.raw")).Last().StartsWith(Ms(EtToUtc(w0.AddMinutes(40))) + ",25000,"),
                  "tick other lane: the other roots over their budget drop only their own trades; NQ's are written: " + TickDiag().Substring(TickDiag().IndexOf("\"lastError\"")));
            // NQ over tickFileMaxMB less the other roots' budget (64 - 16 = 48 MB): NQ dropped (its own budget), ES written
            TicksSet("otherBytes", 0L); TicksSet("diskBytes", 48 * mb + 1);
            FeedRoot("NQ", "NQ 12-26", w0.AddMinutes(41), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot("ES", "ES 12-26", w0.AddMinutes(41), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(ChartBridgeTicks.WriteOnce() == 1 && DiagNum("droppedDiskOther") == "1" && long.Parse(DiagNum("droppedDisk")) == dd0 + 2 &&
                  File.ReadAllLines(Path.Combine(TicksDir(dir), "2026-10-06_ES_12-26.raw")).Last().StartsWith(Ms(EtToUtc(w0.AddMinutes(41))) + ",6000,"),
                  "tick other lane: with another root listed NQ's own budget is tickFileMaxMB less the others' (48 of 64 MB): NQ over it drops its own; ES within its budget is written");
            // NQ only, no other root's files: NQ has the whole of tickFileMaxMB, as before
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ");
            TicksSet("otherBytes", 0L); TicksSet("diskBytes", 48 * mb + 1);
            FeedRoot("NQ", "NQ 12-26", w0.AddMinutes(42), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(ChartBridgeTicks.WriteOnce() == 1, "tick other lane: NQ only and no other root's files: NQ has the whole of tickFileMaxMB (as before)");
            TicksSet("diskBytes", 64 * mb + 1);
            FeedRoot("NQ", "NQ 12-26", w0.AddMinutes(43), 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            Check(ChartBridgeTicks.WriteOnce() == 0 && long.Parse(DiagNum("droppedDisk")) == dd0 + 3, "tick other lane: and over it drops, as before");
            TicksSet("diskBytes", 0L);
            Check(TickDiag().Contains("\"otherMaxMB\":16,\"otherKeepDays\":14,"), "tick other lane: /diag says the budget and the days kept");
        }
        finally { ChartBridgeTicks.QueueMax = qmWas; ChartBridgeTicks.OtherQueueMax = oqWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // 3. pruned: an other root's files of a session over 14 days old, or of a day The Desk refused; NQ never
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
        TickFresh(dir);
        try
        {
            string td = TicksDir(dir);
            Directory.CreateDirectory(td);
            Action<string, string, string> make = (session, contract, root) =>
            {
                string b = Path.Combine(td, session + "_" + contract.Replace(' ', '_'));
                File.WriteAllText(b + ".raw", "1,1,1,1,2,,\n");
                File.WriteAllLines(b + ".state", new[] { "run abcdefabcdef", "tick 0.25", "contract " + contract, "session " + session });
            };
            make("2026-09-21", "ES 12-26", "ES");   // 15 days old: pruned
            make("2026-09-22", "ES 12-26", "ES");   // 14 days old: kept
            make("2026-09-01", "NQ 09-26", "NQ");   // NQ, 35 days old: never pruned
            make("2026-10-02", "ES 12-26", "ES");   // recent, its day refused: pruned
            File.WriteAllText(Path.Combine(td, "2026-10-02_ES_12-26.day.jsonl.refused"), "{}");
            File.WriteAllText(Path.Combine(td, "2026-10-02_ES_12-26.day.last"), "{}");
            make("2026-10-02", "NQ 12-26", "NQ");   // NQ refused: kept (until Anthony rules, as before)
            File.WriteAllText(Path.Combine(td, "2026-10-02_NQ_12-26.day.jsonl.refused"), "{}");
            TickScan();
            Check(TickDiag().Contains("\"2026-09-21 ES 12-26\":{") && TickDiag().Contains("\"2026-10-02 ES 12-26\":{"), "tick prune: the files are known before");
            int n = ChartBridgeTicks.PruneOthers();
            string[] left = Directory.GetFiles(td).Select(Path.GetFileName).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            Check(n == 2 && !left.Any(f => f.StartsWith("2026-09-21_ES_") || f.StartsWith("2026-10-02_ES_")) &&
                  left.Contains("2026-09-22_ES_12-26.raw") && left.Contains("2026-09-01_NQ_09-26.raw") && left.Contains("2026-10-02_NQ_12-26.raw") && left.Contains("2026-10-02_NQ_12-26.day.jsonl.refused"),
                  "tick prune: an other root's session over 14 days old and its refused day go (every file of them); 14 days kept; NQ never: " + string.Join(" ", left));
            Check(Logged("the tick file for 2026-09-21 ES 12-26: its files are deleted (its session is 15 days old (an other root keeps 14))") &&
                  Logged("the tick file for 2026-10-02 ES 12-26: its files are deleted (The Desk refused its day)"), "tick prune: the Output window says each, and why");
            Check(!TickDiag().Contains("\"2026-09-21 ES 12-26\":{") && !TickDiag().Contains("\"2026-10-02 ES 12-26\":{") && DiagNum("pruned") == "2", "tick prune: the keys are forgotten; /diag counts them");
            TickScan();
            Check(ChartBridgeTicks.PruneOthers() == 0 && !TickDiag().Contains("\"2026-09-21 ES 12-26\":{"), "tick prune: nothing comes back, nothing pruned twice");
        }
        finally { ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // 4. an other root's day refused by The Desk goes at once (an older Desk that does not take ES); NQ's refused day stays
        DateTime now = EtToUtc(W(2026, 10, 6, 17, 6));
        ChartBridgeBars.UtcNow = () => now;
        TickFresh(dir);
        Desk desk = new Desk();
        string urlWas = ChartBridgeConfig.DeskUrl;
        ChartBridgeConfig.DeskUrl = desk.Url;
        try
        {
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ, ES");
            DateTime w = W(2026, 10, 6, 9, 30);
            FeedRoot("ES", "ES 12-26", w, 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            FeedRoot("NQ", "NQ 12-26", w, 25000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            ChartBridgeTicks.WriteOnce();
            foreach (string key in new[] { "2026-10-06 ES 12-26", "2026-10-06 NQ 12-26" })
            {
                TickDayBuild h = new TickDayBuild();
                h.Ticks.AddRange(ChartBridgeTicks.ReadAllLive(key));
                ChartBridgeTicks.FinishDay(key, h);
            }
            desk.StatusTicks = body => 400;
            ChartBridgeTicks.SendDays(null);
            string td = TicksDir(dir);
            Check(!Directory.GetFiles(td, "2026-10-06_ES_*").Any() && File.Exists(Path.Combine(td, "2026-10-06_NQ_12-26.raw")) && File.Exists(Path.Combine(td, "2026-10-06_NQ_12-26.day.jsonl.refused")) &&
                  Logged("the tick file for 2026-10-06 ES 12-26: its files are deleted (The Desk refused its day)"),
                  "tick prune: an ES day The Desk refuses is pruned at once; NQ's refused day keeps its raw until Anthony rules, as before");
        }
        finally { desk.Stop(); ChartBridgeConfig.DeskUrl = urlWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }
}
