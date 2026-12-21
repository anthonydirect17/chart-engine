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
//   TicksRawGuard (0.9.3, Directive 005 T1.7): no raw, state or day file that holds trades is deleted without an archive copy of
//     the same size and sha256 that ChartBridge reads itself, on every path (packed, the leftovers of a packed day, the prune of an
//     old or refused other root's day); held: kept, said once, in the ledger and /diag, tried again; held files outside the
//     capture's budget; the alerts; rawArchive not set, not reached, inside the ticks folder; rawGuard = off is 0.9.2's deletes.
// Made-up prices and made-up file contents only; nothing here is market data.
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

    static int outAt;
    static bool LoggedNew(string has) { lock (NinjaTrader.Code.Output.Lines) return NinjaTrader.Code.Output.Lines.Skip(outAt).Any(x => x.Contains(has)); }
    static string Guard() { string d = TickDiag(); int i = d.IndexOf("\"rawGuard\":"), j = d.IndexOf(",\"byRoot\":"); return i >= 0 && j > i ? d.Substring(i, j - i) : d; }
    static string GuardNum(string k) { return Regex.Match(Guard(), "\"" + k + "\":([0-9.]+|null)").Groups[1].Value; }
    static string[] LedgerLines(string dir) { string f = Path.Combine(TicksDir(dir), "tickledger.txt"); return File.Exists(f) ? File.ReadAllLines(f) : new string[0]; }
    static string ArchiveCopy(string src, string arch, bool suffixed)
    {
        Directory.CreateDirectory(arch);
        string sha;
        using (var h = System.Security.Cryptography.SHA256.Create()) sha = BitConverter.ToString(h.ComputeHash(File.ReadAllBytes(src))).Replace("-", "").ToLowerInvariant();
        string to = Path.Combine(arch, Path.GetFileName(src) + (suffixed ? "." + sha.Substring(0, 8) : ""));
        File.Copy(src, to, true);
        File.WriteAllText(to + ".sha256", sha);
        return to;
    }

    static void TicksRawGuard(string dir)
    {
        lock (NinjaTrader.Code.Output.Lines) outAt = NinjaTrader.Code.Output.Lines.Count;   // the Output window's lines from here on (earlier cases said the same keys with rawGuard = off)
        ChartBridgeTicks.ArchiveCheckEveryMs = 0;   // the archive looked at afresh at each look here (its once-a-minute cache: TicksRawGuardPaths)
        // 1. the settings: on by default; off and on; any other value leaves it on; the numbers' floors; the archive line's checks
        ChartBridgeTicks.ResetConfig();
        Check(ChartBridgeTicks.GuardOn && ChartBridgeTicks.HeldMaxBytes == 2048L * 1048576 && ChartBridgeTicks.MinFreeBytes == 20480L * 1048576, "raw guard: on by default, 2048 MB held cap, 20480 MB free floor");
        ChartBridgeTicks.ReadConfig("rawGuard", "off"); bool off = !ChartBridgeTicks.GuardOn;
        ChartBridgeTicks.ReadConfig("rawGuard", "maybe"); bool still = !ChartBridgeTicks.GuardOn;
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        Check(off && still && ChartBridgeTicks.GuardOn, "raw guard: rawGuard = off turns it off, a word it does not know leaves it as it was, on turns it on");
        ChartBridgeTicks.ReadConfig("rawHeldMaxMB", "10"); ChartBridgeTicks.ReadConfig("rawMinFreeMB", "-1");
        Check(ChartBridgeTicks.HeldMaxBytes == 2048L * 1048576 && ChartBridgeTicks.MinFreeBytes == 20480L * 1048576, "raw guard: a cap under 64 MB or a negative floor is not taken");
        ChartBridgeTicks.ReadConfig("rawHeldMaxMB", "4096"); ChartBridgeTicks.ReadConfig("rawMinFreeMB", "0");
        Check(ChartBridgeTicks.HeldMaxBytes == 4096L * 1048576 && ChartBridgeTicks.MinFreeBytes == 0, "raw guard: rawHeldMaxMB and rawMinFreeMB taken");
        ChartBridgeTicks.ResetConfig();
        string td = TicksDir(dir), arch = Path.Combine(dir, "archive", "PC");
        Check(ChartBridgeTicks.ArchiveProblem("archive") != null && ChartBridgeTicks.ArchiveProblem(td) != null && ChartBridgeTicks.ArchiveProblem(Path.Combine(td, "copies")) != null &&
              ChartBridgeTicks.ArchiveProblem(td + Path.DirectorySeparatorChar) != null && ChartBridgeTicks.ArchiveProblem(arch) == null && ChartBridgeTicks.ArchiveProblem(Path.GetDirectoryName(td)) == null,
              "raw guard: rawArchive must be a full path, never the ticks folder or inside it (a file would be its own receipt); the ChartBridge folder above it is a separate place");

        // 2. the raw deleted once packed (NQ): held with no archive set; each reason said once; released by a checked copy
        DateTime now = EtToUtc(W(2026, 10, 6, 17, 6));
        ChartBridgeBars.UtcNow = () => now;
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        if (Directory.Exists(Path.Combine(dir, "archive"))) Directory.Delete(Path.Combine(dir, "archive"), true);
        Desk desk = new Desk();
        string urlWas = ChartBridgeConfig.DeskUrl;
        ChartBridgeConfig.DeskUrl = desk.Url;
        try
        {
            string k = "2026-10-06 NQ 12-26", raw = Path.Combine(td, "2026-10-06_NQ_12-26.raw"), state = Path.Combine(td, "2026-10-06_NQ_12-26.state");
            for (int i = 0; i < 5; i++) FeedRoot("NQ", "NQ 12-26", W(2026, 10, 6, 9, 30).AddSeconds(i), 25000 + i, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            ChartBridgeTicks.WriteOnce(); ChartBridgeTicks.CutOnce();
            TickDayBuild h = new TickDayBuild(); h.Ticks.AddRange(ChartBridgeTicks.ReadAllLive(k));
            ChartBridgeTicks.FinishDay(k, h);
            desk.AnswerTicks = body => "{\"ok\":true,\"stored\":true,\"packed\":true}";
            ChartBridgeTicks.SendDays(null);
            Check(File.Exists(raw) && File.Exists(state) && Lines(dir, "ticks/tickdays.txt").Contains(k + "\texact\t1\t1\t2"),
                  "raw guard: stored and packed but no archive set: the raw and its state are KEPT; tickdays.txt says packed");
            Check(LoggedNew("the tick file for " + k + ": kept, not deleted (The Desk stored and packed it): no archive folder is set (rawArchive in config.txt)") && !LoggedNew("The Desk stored and packed the tick file for " + k + "; the raw file is deleted"),
                  "raw guard: the Output window says it is kept and why; never that it is deleted");
            Check(Guard().Contains("\"on\":true,\"archive\":\"not set\",\"held\":1,") && Guard().Contains("\"" + k + "\":{\"kind\":\"packed\",\"due\":\"The Desk stored and packed it\",\"why\":\"no archive folder is set (rawArchive in config.txt)\",\"word\":\"no-archive\"") &&
                  Guard().Contains("\"note\":\"rawArchive is not set: no raw, state or day file is deleted until it names the archive folder\"") && !DiagFiles().Contains(k),
                  "raw guard: /diag counts it held with its reason; the key is forgotten (the look at the folder tries again): " + Guard());
            string[] led = LedgerLines(dir);
            Check(led.Length == 1 && led[0].StartsWith(k + "\theld\tpacked\tno-archive\trawBytes=" + new FileInfo(raw).Length + "\tat=2026-10-06T21:06:00Z"),
                  "raw guard: one ledger line, the capture design's shape (key, event, words and counts, tab separated): " + string.Join(" | ", led));
            long rawLen = new FileInfo(raw).Length, stLen = new FileInfo(state).Length;
            Check(TickDisk() == FolderSize(dir) - rawLen - stLen && GuardNum("heldMB") == "0",
                  "raw guard: held files never count against tickFileMaxMB (the capture's budget): " + TickDisk() + " of " + FolderSize(dir));
            TickScan(); TickScan();
            Check(File.Exists(raw) && LedgerLines(dir).Length == 1 && GuardNum("held") == "1", "raw guard: looked at again with nothing new: still kept, said once, one ledger line");

            // the archive named but not there; then there with the raw only; a partial and a .sha256 never count
            ChartBridgeTicks.ReadConfig("rawArchive", arch);
            TickScan();
            Check(File.Exists(raw) && LedgerLines(dir).Length == 2 && LedgerLines(dir)[1].StartsWith(k + "\theld\tpacked\tarchive-unreachable\t") && Guard().Contains("\"archive\":\"set, not reached\"") && !Guard().Contains(arch),
                  "raw guard: rawArchive set but the folder not there: kept, the new reason said once; the folder's path is never on /diag");
            Directory.CreateDirectory(arch);
            File.Copy(raw, Path.Combine(arch, Path.GetFileName(raw) + ".part"));
            File.WriteAllText(Path.Combine(arch, Path.GetFileName(raw) + ".sha256"), "0");
            TickScan();
            Check(File.Exists(raw) && LedgerLines(dir).Last().StartsWith(k + "\theld\tpacked\tno-copy\t") && Guard().Contains("the raw file has no copy of the same size in the archive folder") && Guard().Contains("\"archive\":\"set and reached\""),
                  "raw guard: a .part copy (not finished) and a .sha256 alone are never a receipt");
            ArchiveCopy(raw, arch, false);
            TickScan();
            Check(File.Exists(raw) && File.Exists(state) && Guard().Contains("the state file has no copy of the same size in the archive folder"),
                  "raw guard: the raw archived but not its state: nothing deleted, the raw kept too (the state is the sender's ledger)");
            // a state copy of the same size with other bytes: refused, and read once only while nothing changes
            byte[] bad = File.ReadAllBytes(state); bad[0] = (byte)(bad[0] == (byte)'x' ? 'y' : 'x');
            File.WriteAllBytes(Path.Combine(arch, Path.GetFileName(state)), bad);
            TickScan();
            string hashed = GuardNum("hashed");
            TickScan();
            Check(File.Exists(raw) && File.Exists(state) && Guard().Contains("the archive's copy of the state file has the same size but another sha256") && GuardNum("hashed") == hashed,
                  "raw guard: a copy of the same size and another sha256 is refused; looked at again with nothing changed, nothing is read again (the re-review's R2: the remembered refusal answers before any file is hashed): " + hashed + " then " + GuardNum("hashed") + " reads");
            // a copy changed between the check and the delete: not deleted
            ArchiveCopy(state, arch, true);
            ChartBridgeTicks.GuardStepForHarness = () => File.AppendAllText(raw, "1,1,1,1,2,,\n");
            try { TickScan(); } finally { ChartBridgeTicks.GuardStepForHarness = null; }
            Check(File.Exists(raw) && File.Exists(state) && Guard().Contains("the raw file changed while it was checked"),
                  "raw guard: a file that changes between its check and the delete is not deleted");
            // the raw's archive copy now older than the raw (the next copy is <name>.<sha8>): released by the suffixed copies
            ArchiveCopy(raw, arch, true);
            long rawNow = new FileInfo(raw).Length;
            TickScan();
            Check(!File.Exists(raw) && !File.Exists(state) && LoggedNew("the tick file for " + k + " is packed: its files left from a delete cut short are deleted (each file that holds trades had its archive copy checked: the same size and sha256)") &&
                  LedgerLines(dir).Last().StartsWith(k + "\traw-deleted\trawBytes=" + rawNow + "\treceipt=checked\t") &&
                  GuardNum("held") == "0" && GuardNum("released") == "1" && Directory.GetFiles(arch).Length == 8,
                  "raw guard: with a copy of each, the same size and sha256 (named as the file, or as the file and its sha256's first 8 digits), both are deleted, said, in the ledger; the archive untouched: " + string.Join(" ", Directory.GetFiles(arch).Select(Path.GetFileName)) + " " + Guard());
        }
        finally { ChartBridgeTicks.GuardStepForHarness = null; desk.Stop(); ChartBridgeConfig.DeskUrl = urlWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // 3. the prune of another root's day (old, or refused): held without receipts, never registered again, released by them
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        if (Directory.Exists(Path.Combine(dir, "archive"))) Directory.Delete(Path.Combine(dir, "archive"), true);
        try
        {
            Directory.CreateDirectory(td);
            Action<string, string> make = (session, contract) =>
            {
                string b = Path.Combine(td, session + "_" + contract.Replace(' ', '_'));
                File.WriteAllText(b + ".raw", "1,1,1,1,2,,\n2,1,1,1,2,,\n");
                File.WriteAllLines(b + ".state", new[] { "run abcdefabcdef", "tick 0.25", "contract " + contract, "session " + session });
            };
            make("2026-09-21", "ES 12-26");   // 15 days old: due
            make("2026-10-02", "ES 12-26");   // its day refused: due
            File.WriteAllText(Path.Combine(td, "2026-10-02_ES_12-26.day.jsonl.refused"), "{\"made\":\"up\"}");
            File.WriteAllText(Path.Combine(td, "2026-10-02_ES_12-26.day.last"), "{}");
            TickScan();
            Check(!DiagFiles().Contains("2026-09-21 ES 12-26") && !DiagFiles().Contains("2026-10-02 ES 12-26"),
                  "raw guard: another root's day due to be pruned is not registered while held (its old final pull is never asked again): " + DiagFiles());
            int n = ChartBridgeTicks.PruneOthers();
            Check(n == 0 && Directory.GetFiles(td, "*_ES_*").Length == 6 && DiagNum("pruned") == "0" && GuardNum("held") == "2" &&
                  LoggedNew("the tick file for 2026-09-21 ES 12-26: kept, not deleted (its session is 15 days old (an other root keeps 14)): no archive folder is set") &&
                  LoggedNew("the tick file for 2026-10-02 ES 12-26: kept, not deleted (The Desk refused its day): no archive folder is set"),
                  "raw guard: the early prune with no archive: every file of both kept, each said with both reasons: n " + n + ", " + Directory.GetFiles(td, "*_ES_*").Length + " files, " + Guard());
            Check(LedgerLines(dir).Any(l => l.StartsWith("2026-09-21 ES 12-26\theld\told\tno-archive\trawBytes=24\t")) && LedgerLines(dir).Any(l => l.StartsWith("2026-10-02 ES 12-26\theld\trefused\tno-archive\t")),
                  "raw guard: the ledger says held, old or refused, and the reason word: " + string.Join(" | ", LedgerLines(dir)));
            ChartBridgeTicks.ReadConfig("rawArchive", arch);
            foreach (string f in Directory.GetFiles(td, "*_ES_*").Where(f => f.EndsWith(".raw") || f.EndsWith(".state"))) ArchiveCopy(f, arch, false);
            n = ChartBridgeTicks.PruneOthers();
            Check(n == 1 && !Directory.GetFiles(td, "2026-09-21_ES_*").Any() && Directory.GetFiles(td, "2026-10-02_ES_*").Length == 4 &&
                  Guard().Contains("the refused day file has no copy of the same size in the archive folder") && DiagNum("pruned") == "1" &&
                  LedgerLines(dir).Any(l => l.StartsWith("2026-09-21 ES 12-26\tpruned\told\trawBytes=24\treceipt=checked\t")),
                  "raw guard: the old day with its raw and state archived is pruned; the refused day keeps everything until its refused day file is archived too: n " + n + " " + string.Join(" ", Directory.GetFiles(td).Select(Path.GetFileName)) + " " + DiagNum("pruned") + " " + string.Join(" | ", LedgerLines(dir)));
            ArchiveCopy(Path.Combine(td, "2026-10-02_ES_12-26.day.jsonl.refused"), arch, false);
            n = ChartBridgeTicks.PruneOthers();
            Check(n == 1 && !Directory.GetFiles(td, "*_ES_*").Any() && GuardNum("held") == "0" && GuardNum("released") == "2" &&
                  LoggedNew("the tick file for 2026-10-02 ES 12-26: its files are deleted (The Desk refused its day): a root other than NQ keeps no day The Desk refused and nothing older than 14 days, so it never takes NQ's room (each file that holds trades had its archive copy checked"),
                  "raw guard: with the refused day file archived too, it is pruned (its .day.last, a copy of a part The Desk stored, needs none)");

            // the archive is the ticks folder itself: refused, never a file's own receipt
            make("2026-09-20", "ES 12-26");
            ChartBridgeTicks.ReadConfig("rawArchive", td);
            Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-20_ES_12-26.raw")) && Guard().Contains("the rawArchive line cannot be used: it is the ticks folder or inside it") &&
                  Guard().Contains("\"archive\":\"not usable: it is the ticks folder or inside it (a file would be its own receipt)\""),
                  "raw guard: rawArchive naming the ticks folder: nothing deleted (a file would be its own copy)");

            // the alerts: held over the cap, the drive low; nothing deleted; said once each, and when over
            ChartBridgeTicks.ReadConfig("rawArchive", Path.Combine(dir, "archive", "nowhere"));
            ChartBridgeTicks.PruneOthers();
            long capWas = ChartBridgeTicks.HeldMaxBytes;
            Func<string, long> freeWas = ChartBridgeTicks.FreeBytesOf;
            try
            {
                ChartBridgeTicks.HeldMaxBytes = 10;
                ChartBridgeTicks.PruneOthers();
                Check(File.Exists(Path.Combine(td, "2026-09-20_ES_12-26.raw")) && LoggedNew("ERROR: the tick file: the files held for want of an archive copy are 0 MB, over rawHeldMaxMB") &&
                      Guard().Contains("\"alert\":\"the files held for want of an archive copy") && LedgerLines(dir).Count(l => l.StartsWith("folder\talert\theld-over-cap\t")) == 1,
                      "raw guard: held files over rawHeldMaxMB: the alert (Output window ERROR, /diag, the ledger), nothing deleted");
                ChartBridgeTicks.PruneOthers();
                Check(LedgerLines(dir).Count(l => l.StartsWith("folder\talert\t")) == 1, "raw guard: the alert said once while it stands");
                ChartBridgeTicks.HeldMaxBytes = capWas;
                ChartBridgeTicks.FreeBytesOf = f => 5L * 1048576;
                ChartBridgeTicks.PruneOthers();
                Check(Guard().Contains("\"alert\":\"the ticks folder's drive has 5 MB free, under rawMinFreeMB (20480 MB), with 0 MB of files held for want of an archive copy: nothing is deleted for it\"") &&
                      GuardNum("freeMB") == "5" && LedgerLines(dir).Any(l => l.StartsWith("folder\talert\tdisk-low\theldMB=0\tfreeMB=5\t")) && File.Exists(Path.Combine(td, "2026-09-20_ES_12-26.raw")),
                      "raw guard: the drive under rawMinFreeMB: the alert, nothing deleted: " + Guard());
                ChartBridgeTicks.FreeBytesOf = f => 50000L * 1048576;
                ChartBridgeTicks.PruneOthers();
                Check(Guard().Contains("\"alert\":null") && LedgerLines(dir).Last().StartsWith("folder\talert-over\t") && LoggedNew("the tick file: the raw guard's alert is over"), "raw guard: the alert is over, said");
            }
            finally { ChartBridgeTicks.HeldMaxBytes = capWas; ChartBridgeTicks.FreeBytesOf = freeWas; }

            // files held and then taken away by another hand: forgotten, said
            foreach (string f in Directory.GetFiles(td, "2026-09-20_ES_*")) File.Delete(f);
            ChartBridgeTicks.CutOnce();   // the folder counted again (at every cut)
            Check(GuardNum("held") == "0" && LedgerLines(dir).Last().StartsWith("2026-09-20 ES 12-26\theld-gone\t"), "raw guard: held files gone by another hand: forgotten, in the ledger");

            // rawGuard = off: 0.9.2's prune, said as without a receipt
            make("2026-09-19", "ES 12-26");
            ChartBridgeTicks.ReadConfig("rawGuard", "off");
            int ledgerWas = LedgerLines(dir).Length;
            Check(ChartBridgeTicks.PruneOthers() == 1 && !Directory.GetFiles(td, "2026-09-19_ES_*").Any() && GuardNum("withoutReceipt") == "1" &&
                  LedgerLines(dir).Length == ledgerWas &&
                  Guard().Contains("\"on\":false,\"archive\":\"not asked (rawGuard = off)\"") && Guard().Contains("rawGuard = off: the raw, state and day files are deleted without an archive receipt (0.9.2's behaviour)") &&
                  LoggedNew("the tick file for 2026-09-19_ES_12-26: its files are deleted (its session is 17 days old (an other root keeps 14)): a root other than NQ keeps no day The Desk refused and nothing older than 14 days, so it never takes NQ's room") &&
                  !LoggedNew("the tick file for 2026-09-19_ES_12-26: its files are deleted (its session is 17 days old (an other root keeps 14)): a root other than NQ keeps no day The Desk refused and nothing older than 14 days, so it never takes NQ's room ("),
                  "raw guard: rawGuard = off: pruned with no receipt asked, 0.9.2's Output words, no ledger line (0.9.2 had none); /diag says off: " + Guard() + " | " + string.Join(" | ", LedgerLines(dir)));
            Check(Directory.GetFiles(arch).Length > 0 && File.Exists(Path.Combine(td, "tickledger.txt")), "raw guard: the archive and the ledger are never deleted by ChartBridge");
        }
        finally { ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }

    // A directory link (a symlink on Linux and macOS, a junction on Windows): true when made.
    static bool LinkDir(string link, string target)
    {
        try
        {
            System.Diagnostics.ProcessStartInfo p = Path.DirectorySeparatorChar == '\\'
                ? new System.Diagnostics.ProcessStartInfo("cmd", "/c mklink /J \"" + link + "\" \"" + target + "\"")
                : new System.Diagnostics.ProcessStartInfo("ln", "-s \"" + target + "\" \"" + link + "\"");
            p.UseShellExecute = false; p.RedirectStandardOutput = true; p.RedirectStandardError = true;
            using (var pr = System.Diagnostics.Process.Start(p)) { pr.WaitForExit(10000); }
            return Directory.Exists(link);
        }
        catch (Exception) { return false; }
    }
    static void MakeEs(string td, string session, bool dayWaiting)
    {
        Directory.CreateDirectory(td);
        string b = Path.Combine(td, session + "_ES_12-26");
        File.WriteAllText(b + ".raw", "1,1,1,1,2,,\n2,1,1,1,2,,\n");
        File.WriteAllLines(b + ".state", new[] { "run abcdefabcdef", "tick 0.25", "contract ES 12-26", "session " + session });
        if (dayWaiting) File.WriteAllText(b + ".day.jsonl", "{\"made\":\"up\"}\n");
    }

    // 0.9.3, the independent review's fixes: B1 (an alias of the ticks folder is never the archive), S1 (the archive looked at once a
    // minute), S2 (a base held while the folder is read is not "gone"), S3 (the guard on the packed ask, the refused day's immediate
    // prune and a held day's waiting day file), S4 (the start line; a batch the disk refuses is counted), N4.
    static void TicksRawGuardPaths(string dir)
    {
        string td = TicksDir(dir), root = Path.Combine(dir, "archive2"), arch = Path.Combine(root, "real");
        int everyWas = ChartBridgeTicks.ArchiveCheckEveryMs;
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        ChartBridgeTicks.ArchiveCheckEveryMs = 0;
        if (Directory.Exists(root)) { foreach (string l in Directory.GetDirectories(root)) if ((new DirectoryInfo(l).Attributes & FileAttributes.ReparsePoint) != 0) Directory.Delete(l); Directory.Delete(root, true); }
        Directory.CreateDirectory(arch);
        try
        {
            // B1: a link to the ticks folder named as the archive passes the path check but never gives a receipt
            MakeEs(td, "2026-09-21", false);
            foreach (string f in Directory.GetFiles(td, "2026-09-21_ES_*")) ArchiveCopy(f, arch, false);
            string alias = Path.Combine(root, "alias");
            if (LinkDir(alias, td))
            {
                ChartBridgeTicks.ReadConfig("rawArchive", alias);
                Check(ChartBridgeTicks.ArchiveProblem(alias) == null, "raw guard B1: the link passes the path check (it names another folder)");
                Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-21_ES_12-26.raw")) && File.Exists(Path.Combine(td, "2026-09-21_ES_12-26.state")) &&
                      Guard().Contains("it is the ticks folder under another name, inside it, or holds it") && Guard().Contains("\"archive\":\"not usable\"") &&
                      !Directory.GetFiles(td, "tickguard.*").Any() && !Directory.GetFiles(arch, "tickguard.*").Any(),
                      "raw guard B1: rawArchive a link to the ticks folder: the check marker is seen there, so nothing is deleted (each file would be its own receipt); both markers removed: " + Guard());
                // a link to the real archive inside the ticks folder: the archive is reachable from inside the ticks folder: refused too
                string inside = Path.Combine(td, "linked-archive");
                if (LinkDir(inside, arch))
                {
                    ChartBridgeTicks.ReadConfig("rawArchive", arch);
                    Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-21_ES_12-26.raw")) && Guard().Contains("it is the ticks folder under another name, inside it, or holds it"),
                          "raw guard B1: the archive seen inside the ticks folder (a link there): refused, nothing deleted");
                    Directory.Delete(inside);
                }
                else Console.WriteLine("skip raw guard B1: no directory link could be made inside the ticks folder here");
                Directory.Delete(alias);
            }
            else Console.WriteLine("skip raw guard B1: no directory link could be made here (the archive-as-the-ticks-folder case is still checked by path and by the folder holding it)");
            // the archive a real subfolder of the ticks folder (the path check), and the folder that holds the ticks folder (the probe)
            ChartBridgeTicks.ReadConfig("rawArchive", Path.Combine(td, "sub"));
            Directory.CreateDirectory(Path.Combine(td, "sub"));
            Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-21_ES_12-26.raw")) && Guard().Contains("it is the ticks folder or inside it"),
                  "raw guard B1: the archive a subfolder of the ticks folder: refused, nothing deleted");
            Directory.Delete(Path.Combine(td, "sub"));
            ChartBridgeTicks.ReadConfig("rawArchive", Path.GetDirectoryName(td));
            Check(ChartBridgeTicks.ArchiveProblem(Path.GetDirectoryName(td)) == null && ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-21_ES_12-26.raw")) &&
                  Guard().Contains("it is the ticks folder under another name, inside it, or holds it") && !Directory.GetFiles(Path.GetDirectoryName(td), "tickguard.*").Any(),
                  "raw guard B1: the folder that holds the ticks folder: the marker is seen below it: refused, nothing deleted, the marker removed");
            ChartBridgeTicks.ReadConfig("rawArchive", arch);
            Check(ChartBridgeTicks.PruneOthers() == 1 && !Directory.GetFiles(td, "2026-09-21_ES_*").Any(), "raw guard B1: the real archive: released");

            // S1: the archive looked at once a minute: two held days, two looks: one probe; a minute later: one more
            ChartBridgeTicks.ArchiveCheckEveryMs = 60000;
            ChartBridgeTicks.ReadConfig("rawArchive", Path.Combine(root, "offline"));
            MakeEs(td, "2026-09-20", false); MakeEs(td, "2026-09-19", false);
            long p0 = long.Parse(GuardNum("probes"));
            ChartBridgeTicks.PruneOthers(); ChartBridgeTicks.PruneOthers();
            Check(long.Parse(GuardNum("probes")) == p0 + 1 && GuardNum("held") == "2" && Guard().Contains("\"archive\":\"set, not reached\""),
                  "raw guard S1: an archive not reached is looked at once for every key of a look and every look of the minute (one probe for two days, two looks): " + GuardNum("probes"));
            ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 1)).AddSeconds(1);
            ChartBridgeTicks.PruneOthers();
            Check(long.Parse(GuardNum("probes")) == p0 + 2, "raw guard S1: a minute later it is looked at again");
            ChartBridgeTicks.ReadConfig("rawArchive", arch);
            ChartBridgeTicks.PruneOthers();
            Check(long.Parse(GuardNum("probes")) == p0 + 4 && GuardNum("held") == "2", "raw guard S1 and R1: a new rawArchive line is looked at at once, and a usable archive is never taken from memory (one look each day; no copies yet: still held): " + GuardNum("probes"));
            ChartBridgeTicks.ArchiveCheckEveryMs = 0;
            ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0));
            foreach (string f in Directory.GetFiles(td, "2026-09-*_ES_*")) ArchiveCopy(f, arch, false);
            Check(ChartBridgeTicks.PruneOthers() == 2 && GuardNum("held") == "0", "raw guard S1: both released with their copies");

            // R1: an archive found usable, then re-pointed at the ticks folder inside the minute: never trusted from memory, kept
            ChartBridgeTicks.ArchiveCheckEveryMs = 60000;
            string swap = Path.Combine(root, "swap"), swapReal = Path.Combine(root, "swap-real");
            Directory.CreateDirectory(swap);
            MakeEs(td, "2026-09-15", false);
            ChartBridgeTicks.ReadConfig("rawArchive", swap);
            Check(ChartBridgeTicks.PruneOthers() == 0 && Guard().Contains("\"2026-09-15 ES 12-26\":{\"kind\":\"prune\"") && Guard().Contains("no copy of the same size"), "raw guard R1: the archive usable, no copy yet: held");
            Directory.Move(swap, swapReal);
            if (LinkDir(swap, td))
            {
                Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-15_ES_12-26.raw")) && File.Exists(Path.Combine(td, "2026-09-15_ES_12-26.state")) &&
                      Guard().Contains("it is the ticks folder under another name, inside it, or holds it"),
                      "raw guard R1: the same archive line re-pointed at the ticks folder inside the minute: looked at again, refused, the files kept: " + Guard());
                Directory.Delete(swap);
                // and re-pointed while the receipts are being read: the last look before the delete refuses it
                Directory.Move(swapReal, swap);
                foreach (string f in Directory.GetFiles(td, "2026-09-15_ES_*")) ArchiveCopy(f, swap, false);
                ChartBridgeTicks.ReadConfig("rawArchive", swap);   // the refusal of a minute ago forgotten: this look reads the receipts
                long h0 = long.Parse(GuardNum("hashed"));
                ChartBridgeTicks.GuardHashedForHarness = () => { Directory.Move(swap, swapReal); LinkDir(swap, td); };
                try { Check(ChartBridgeTicks.PruneOthers() == 0 && File.Exists(Path.Combine(td, "2026-09-15_ES_12-26.raw")) && Guard().Contains("it is the ticks folder under another name"),
                            "raw guard R1: re-pointed after the receipts were read: the identity is looked at again right before the delete, refused, the files kept: " + GuardNum("hashed") + " reads"); }
                finally { ChartBridgeTicks.GuardHashedForHarness = null; }
                Check(long.Parse(GuardNum("hashed")) > h0, "raw guard R1: that look did read the receipts (the last identity look came after them)");
                Directory.Delete(swap);
            }
            else Console.WriteLine("skip raw guard R1: no directory link could be made here");
            if (!Directory.Exists(swap)) Directory.Move(swapReal, swap);
            ChartBridgeTicks.ReadConfig("rawArchive", swap);
            foreach (string f in Directory.GetFiles(td, "2026-09-15_ES_*")) ArchiveCopy(f, swap, false);
            Check(ChartBridgeTicks.PruneOthers() == 1 && !Directory.GetFiles(td, "2026-09-15_ES_*").Any(), "raw guard R1: back to the real archive: released");
            ChartBridgeTicks.ArchiveCheckEveryMs = 0;
            // the markers of a run cut short (older than an hour) are deleted at the sender's start, in the ticks folder and the
            // archive's top; a recent one, and any other name, stay
            DateTime hNow = ChartBridgeBars.UtcNow();
            string g = new string('a', 32), g2 = new string('b', 32);
            File.WriteAllText(Path.Combine(td, "tickguard." + g + ".probe"), "x"); File.SetLastWriteTimeUtc(Path.Combine(td, "tickguard." + g + ".probe"), hNow.AddHours(-2));
            File.WriteAllText(Path.Combine(swap, "tickguard." + g + ".probe"), "x"); File.SetLastWriteTimeUtc(Path.Combine(swap, "tickguard." + g + ".probe"), hNow.AddHours(-2));
            File.WriteAllText(Path.Combine(td, "tickguard." + g2 + ".probe"), "x"); File.SetLastWriteTimeUtc(Path.Combine(td, "tickguard." + g2 + ".probe"), hNow.AddMinutes(-10));
            File.WriteAllText(Path.Combine(td, "tickguard.old.probe"), "x"); File.SetLastWriteTimeUtc(Path.Combine(td, "tickguard.old.probe"), hNow.AddHours(-2));
            int cleaned = (int)typeof(ChartBridgeTicks).GetMethod("CleanProbes", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
            Check(cleaned == 2 && !File.Exists(Path.Combine(td, "tickguard." + g + ".probe")) && !File.Exists(Path.Combine(swap, "tickguard." + g + ".probe")) &&
                  File.Exists(Path.Combine(td, "tickguard." + g2 + ".probe")) && File.Exists(Path.Combine(td, "tickguard.old.probe")),
                  "raw guard: check markers older than an hour are deleted at the start (ticks folder and archive); a recent one and any other name stay");
            File.Delete(Path.Combine(td, "tickguard." + g2 + ".probe")); File.Delete(Path.Combine(td, "tickguard.old.probe"));
            ChartBridgeTicks.ReadConfig("rawArchive", arch);

            // S3 (c) and N1: a held old day with a waiting day file: the day file is the prune's, never sent; released with its copy
            MakeEs(td, "2026-09-18", true);
            ChartBridgeTicks.ReadConfig("rawArchive", null);
            ChartBridgeTicks.ReadConfig("rawArchive", "");
            Check(ChartBridgeTicks.PruneOthers() == 0 && GuardNum("held") == "1", "raw guard S3: the old day with a waiting day file held (no archive set)");
            Desk desk0 = new Desk();
            string url0 = ChartBridgeConfig.DeskUrl;
            ChartBridgeConfig.DeskUrl = desk0.Url;
            try
            {
                ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 17, 6));
                int sent0 = ChartBridgeTicks.SendDays(null);
                Check(sent0 == 0 && desk0.AllTicks().Count == 0 && File.Exists(Path.Combine(td, "2026-09-18_ES_12-26.day.jsonl")),
                      "raw guard N1: the waiting day file of a held day is never sent (the day is the prune's)");
            }
            finally { desk0.Stop(); ChartBridgeConfig.DeskUrl = url0; ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 6, 10, 0)); }
            ChartBridgeTicks.ReadConfig("rawArchive", arch);
            foreach (string f in Directory.GetFiles(td, "2026-09-18_ES_*").Where(f => !f.EndsWith(".day.jsonl"))) ArchiveCopy(f, arch, false);
            Check(ChartBridgeTicks.PruneOthers() == 0 && Guard().Contains("the day file has no copy of the same size in the archive folder"), "raw guard S3: the waiting day file needs its own copy");
            ArchiveCopy(Path.Combine(td, "2026-09-18_ES_12-26.day.jsonl"), arch, false);
            Check(ChartBridgeTicks.PruneOthers() == 1 && !Directory.GetFiles(td, "2026-09-18_ES_*").Any(), "raw guard S3: released with every copy");
            // N1: an unregistered day file's key is its own key, never the file base
            Check((string)typeof(ChartBridgeTicks).GetMethod("DayKeyOf", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { Path.Combine(td, "2026-09-17_ES_12-26.day.jsonl") }) == "2026-09-17 ES 12-26",
                  "raw guard N1: a day file not registered gets its key (2026-09-17 ES 12-26), not its file base");

            // S2: a base held while the folder was being read is not taken for gone
            var held = (System.Collections.IDictionary)typeof(ChartBridgeTicks).GetField("HeldBases", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null);
            Type hdType = typeof(ChartBridgeTicks).GetNestedType("HeldDay", BindingFlags.NonPublic);
            object hd = Activator.CreateInstance(hdType); hdType.GetField("Key").SetValue(hd, "2026-09-16 ES 12-26"); hdType.GetField("Word").SetValue(hd, "no-archive");
            var gac = typeof(ChartBridgeTicks).GetMethod("GuardAfterCount", BindingFlags.NonPublic | BindingFlags.Static);
            lock (held) held["2026-09-16_ES_12-26"] = hd;   // held after the folder was read: not in that read's snapshot
            gac.Invoke(null, new object[] { new HashSet<string>(), new HashSet<string>(), true });
            Check(held.Contains("2026-09-16_ES_12-26") && !LedgerLines(dir).Any(l => l.StartsWith("2026-09-16 ES 12-26\theld-gone")),
                  "raw guard S2: a day held after the folder was read is not taken for gone by that read");
            gac.Invoke(null, new object[] { new HashSet<string> { "2026-09-16_ES_12-26" }, new HashSet<string>(), true });
            Check(!held.Contains("2026-09-16_ES_12-26") && LedgerLines(dir).Any(l => l.StartsWith("2026-09-16 ES 12-26\theld-gone")), "raw guard S2: held when read and no file left: gone");
        }
        finally { ChartBridgeTicks.ArchiveCheckEveryMs = everyWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // S3 (a): the packed ask: DeleteRaw held with no copy, released once the copies are there (the next look)
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 9, 16, 30));   // Friday
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        ChartBridgeTicks.ArchiveCheckEveryMs = 0;
        ChartBridgeTicks.ReadConfig("rawArchive", arch);
        typeof(ChartBridgeTicks).GetMethod("LoadDays", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, null);
        Desk desk = new Desk();
        string urlWas = ChartBridgeConfig.DeskUrl;
        ChartBridgeConfig.DeskUrl = desk.Url;
        try
        {
            for (int i = 0; i < 4; i++) Feed(W(2026, 10, 6, 9, 30).AddSeconds(i), 25000 + i * 0.25, 1);
            ChartBridgeTicks.WriteOnce();
            TickScan();
            string k6 = "2026-10-06 NQ 12-26", raw6 = Path.Combine(td, "2026-10-06_NQ_12-26.raw"), state6 = Path.Combine(td, "2026-10-06_NQ_12-26.state");
            desk.AnswerTicks = body => "{\"ok\":true,\"stored\":true,\"packed\":false}";
            ChartBridgeTicks.FinishDay(k6, HistOf(ChartBridgeTicks.ReadAllLive(k6)));
            ChartBridgeTicks.SendDays(null);
            Check(File.Exists(ChartBridgeTicks.LastPartFile(k6)) && File.Exists(raw6), "raw guard S3: stored, not packed: the last part kept");
            desk.AnswerTicks = body => "{\"ok\":true,\"duplicate\":true,\"stored\":true,\"packed\":true}";
            ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 12, 8, 20));   // Monday morning window
            int asked = ChartBridgeTicks.AskPacked(null);
            Check(asked == 1 && File.Exists(raw6) && File.Exists(state6) && Lines(dir, "ticks/tickdays.txt").Contains(k6 + "\texact\t1\t1\t2") &&
                  LoggedNew("the tick file for " + k6 + ": kept, not deleted (The Desk stored and packed it): the raw file has no copy of the same size in the archive folder"),
                  "raw guard S3: the packed ask answers packed with no copy in the archive: tickdays.txt packed, the raw and the state kept and said");
            Check(ChartBridgeTicks.AskPacked(null) == 0, "raw guard S3: a packed day is never asked again (the look at the folder tries the delete)");
            ArchiveCopy(raw6, arch, false); ArchiveCopy(state6, arch, false);
            TickScan();
            Check(!File.Exists(raw6) && !File.Exists(state6) && !File.Exists(ChartBridgeTicks.LastPartFile(k6)) && LedgerLines(dir).Last().StartsWith(k6 + "\traw-deleted\t"),
                  "raw guard S3: the copies there: released at the next look, raw-deleted in the ledger");
            // N4: a packed day's files left with nothing that holds trades (its .day.last only): deleted, no raw-deleted line
            File.WriteAllLines(Path.Combine(td, "2026-10-05_NQ_12-26.state"), new[] { "run abcdefabcdef", "tick 0.25", "contract NQ 12-26", "session 2026-10-05" });
            int ledgerN = LedgerLines(dir).Length;
            string why = (string)typeof(ChartBridgeTicks).GetMethod("DeleteFiles", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { "2026-10-05 NQ 12-26", false });
            Check(why != null && File.Exists(Path.Combine(td, "2026-10-05_NQ_12-26.state")), "raw guard N4: a state alone still needs its copy: " + why);
            ArchiveCopy(Path.Combine(td, "2026-10-05_NQ_12-26.state"), arch, false);
            File.WriteAllText(ChartBridgeTicks.LastPartFile("2026-10-04 NQ 12-26"), "{}");
            ledgerN = LedgerLines(dir).Length;
            why = (string)typeof(ChartBridgeTicks).GetMethod("DeleteFiles", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { "2026-10-04 NQ 12-26", false });
            Check(why == null && !File.Exists(ChartBridgeTicks.LastPartFile("2026-10-04 NQ 12-26")) && LedgerLines(dir).Length == ledgerN,
                  "raw guard N4: only a .day.last left: deleted (no receipt needed), and no raw-deleted ledger line");
        }
        finally { desk.Stop(); ChartBridgeConfig.DeskUrl = urlWas; ChartBridgeTicks.ArchiveCheckEveryMs = everyWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // S3 (b): a refused ES day: set aside, the immediate prune held (no copy), released once copied
        DateTime now = EtToUtc(W(2026, 10, 6, 17, 6));
        ChartBridgeBars.UtcNow = () => now;
        TickFresh(dir);
        ChartBridgeTicks.ReadConfig("rawGuard", "on");
        ChartBridgeTicks.ArchiveCheckEveryMs = 0;
        ChartBridgeTicks.ReadConfig("rawArchive", arch);
        Desk desk2 = new Desk();
        ChartBridgeConfig.DeskUrl = desk2.Url;
        try
        {
            ChartBridgeTicks.ReadConfig("tickFileRoots", "NQ, ES");
            FeedRoot("ES", "ES 12-26", W(2026, 10, 6, 9, 30), 6000, 1, 1, ChartBridgeSides.BidAsk, double.NaN, double.NaN);
            ChartBridgeTicks.WriteOnce();
            string k = "2026-10-06 ES 12-26";
            TickDayBuild h = new TickDayBuild(); h.Ticks.AddRange(ChartBridgeTicks.ReadAllLive(k));
            ChartBridgeTicks.FinishDay(k, h);
            desk2.StatusTicks = body => 400;
            ChartBridgeTicks.SendDays(null);
            string b = Path.Combine(td, "2026-10-06_ES_12-26");
            Check(File.Exists(b + ".raw") && File.Exists(b + ".state") && File.Exists(b + ".day.jsonl.refused") && GuardNum("held") == "1" &&
                  LoggedNew("the tick file for " + k + ": kept, not deleted (The Desk refused its day): the raw file has no copy of the same size in the archive folder"),
                  "raw guard S3: a refused ES day is set aside and its immediate prune held: nothing deleted, said");
            foreach (string f in Directory.GetFiles(td, "2026-10-06_ES_*").Where(ChartBridgeTicks.Guarded)) ArchiveCopy(f, arch, true);
            Check(ChartBridgeTicks.PruneOthers() == 1 && !Directory.GetFiles(td, "2026-10-06_ES_*").Any(), "raw guard S3: the refused day released once its raw, state and refused day file are copied");
        }
        finally { desk2.Stop(); ChartBridgeConfig.DeskUrl = urlWas; ChartBridgeTicks.ArchiveCheckEveryMs = everyWas; ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }

        // S4: the start line when on with no archive; none when off or when set
        lock (NinjaTrader.Code.Output.Lines) outAt = NinjaTrader.Code.Output.Lines.Count;
        ChartBridgeTicks.Stop(); ChartBridgeTicks.ResetConfig();
        ChartBridgeTicks.Start(); ChartBridgeTicks.Stop();
        Check(LoggedNew("the tick file: rawGuard is on and rawArchive is not set: holding every delete (no archive set)"), "raw guard S4: on with no archive: one Output line at the start");
        lock (NinjaTrader.Code.Output.Lines) outAt = NinjaTrader.Code.Output.Lines.Count;
        ChartBridgeTicks.ReadConfig("rawGuard", "off"); ChartBridgeTicks.Start(); ChartBridgeTicks.Stop();
        ChartBridgeTicks.ReadConfig("rawGuard", "on"); ChartBridgeTicks.ReadConfig("rawArchive", arch); ChartBridgeTicks.Start(); ChartBridgeTicks.Stop();
        Check(!LoggedNew("rawGuard is on and rawArchive is not set"), "raw guard S4: no such line when off, or when rawArchive is set");
        ChartBridgeTicks.ResetConfig();

        // S4: a batch the disk refuses is counted as dropped (droppedDisk), never lost unseen
        ChartBridgeBars.UtcNow = () => EtToUtc(W(2026, 10, 5, 17, 30));
        TickFresh(dir);
        try
        {
            Directory.CreateDirectory(Path.Combine(td, "2026-10-06_NQ_12-26.raw"));   // the raw's name taken by a folder: the write fails
            long dd0 = long.Parse(DiagNum("droppedDisk"));
            for (int i = 0; i < 3; i++) Feed(W(2026, 10, 6, 9, 30).AddSeconds(i), 25000, 1);
            int wrote = ChartBridgeTicks.WriteOnce();
            Check(wrote == 0 && long.Parse(DiagNum("droppedDisk")) == dd0 + 3 && TickDiag().Contains("the tick file could not be written (") && TickDiag().Contains("3 trades not written"),
                  "raw guard S4: a batch the disk refuses is counted in droppedDisk and said: " + DiagNum("droppedDisk"));
            Directory.Delete(Path.Combine(td, "2026-10-06_NQ_12-26.raw"));
        }
        finally { ChartBridgeTicks.ResetConfig(); typeof(ChartBridgeTicks).GetField("capturing", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, false); }
    }
}
