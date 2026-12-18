// ChartBridge 0.4.0 (protocol v3): stop-limit and MIT entries (orderTypes = on) and Order Strategies (strategies = on).
// Part of the ChartBridge add-on; install with ChartBridgeOrders.cs. See nt8/PROTOCOL.md, "Protocol v3", "Order types" and
// "Order Strategies".
//
// This file is the rest of the ChartBridgeOrders class (a partial class), so every v2 gate and the per-fill bracket
// machinery are the same code: the order goes through PlaceOrderLocked (gates 1 to 8, the cap on the position, the tick
// grid, the side of the market, the rate limit, strict keys), and each fill increment goes through KeepBracket and the
// stop-already-traded check, the legs check, the missing-stop alarm, "never opens a position" and Flatten as in v2. What
// lives here:
//   - the two switches (config.txt orderTypes and strategies, ON by default since Anthony's 2026-10-07 decision; an off line
//     gives 0.3.8 exactly: the hooks in
//     ChartBridgeOrders.cs do nothing while a switch is off);
//   - the price rules of a stop-limit and an MIT (PROTOCOL "Order types");
//   - order.strategy: its strict reading and every rule of its table, refusals naming the key;
//   - the allocation rule (largest remainder, a tie to the later target, a 0-contract target dropped);
//   - per fill increment, one stop and target OCO pair per target bucket, named "... k<bucket>";
//   - the bar trail (next build, Anthony's task "Strategy creator: bar trail option", and his answers of 2026-11-01): the stop
//     behind the low (long) or the high (short) of the last barTrail completed bars of its kind (minute bars of barTrailSize
//     minutes, or NinjaTrader's Range bars of barTrailSize ticks), barTrailOffset ticks beyond, set only when a bar closes and,
//     with barTrailStart, only once the open profit reached it; the bars are ChartBridge's own, built here from the trades it
//     sees (a bar seen only in part, or a range bar not proven NinjaTrader's, is never used);
//   - breakeven and trailing on ChartBridge's live trades: never loosens, never at or through the last trade, at most one
//     move per stop per 500 ms, a change on the working stop; a rejected move leaves the stop and raises an error;
//   - managed.txt (what a restart needs) and the restart: resumed, or every stop left where it is and said so;
//   - the managed message, to signed-in v3 pages (the one v3 handshake and send, ChartBridgeV3.cs);
//   - for Merge (lane B4): the target shares of an entry and what happens to its management after a swap;
//   - for the copier (lane B5): each fill increment of a strategy entry reaches CopierLeaderFill once, with its stop.
// Written in C# 5 syntax (NinjaTrader 8 compiles NinjaScript as C# 5).
#region Using declarations
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using NinjaTrader.Cbi;
#endregion

namespace NinjaTrader.NinjaScript.AddOns
{
    public static partial class ChartBridgeOrders
    {
        // ---------------------------------------------------------- switches (config.txt, on by default; Anthony 2026-10-07)
        // PROTOCOL "v3 switches": on unless config.txt has an off line (off, false or 0; any other value is off, with one Output line).
        // Integration (0.4.0): one source of truth for every v3 switch, ChartBridgeSwitches in ChartBridgeV3.cs. ChartBridgeConfig.Load
        // records orderTypes and strategies there, so trading.switches and this file can never disagree.
        public static bool OrderTypesOn { get { return ChartBridgeV3.OrderTypes; } }
        public static bool StrategiesOn { get { return ChartBridgeV3.Strategies; } }

        private static void ResetV3Config() { }   // the switches' default (on, Anthony 2026-10-07) is set in one place: ChartBridgeSwitches.Reset, in ChartBridgeConfig.Load

        // Called first by ReadConfig: the keys are ChartBridgeSwitches' (read in ChartBridgeConfig.Load before this); taken here only.
        private static bool ReadV3Config(string key, string val) { return key == "orderTypes" || key == "strategies"; }

        // ---------------------------------------------------------- order types (PROTOCOL "Order types")
        // Strict keys: limitOffset and limitPrice exist only while orderTypes is on (off: unknown keys, refused as in 0.3.8).
        private static string[] WithV3Keys(string type, string[] allowed)
        {
            if (type == "order" && OrderTypesOn) return allowed.Concat(new[] { "limitOffset", "limitPrice" }).ToArray();
            return allowed;
        }

        private static bool NewKind(string kind) { return kind == "stopLimit" || kind == "mit"; }

        // The name's last word for a resting entry of a new kind: "CB#1a2b3c4d atm s8 t16 sl", "... mit".
        private static string KindSuffix(string kind) { return kind == "stopLimit" ? " sl" : kind == "mit" ? " mit" : ""; }

        private static OrderType OrderTypeOf(string kind)
        {
            if (kind == "market") return OrderType.Market;
            if (kind == "limit") return OrderType.Limit;
            if (kind == "stopLimit") return OrderType.StopLimit;
            if (kind == "mit") return OrderType.MIT;
            return OrderType.StopMarket;
        }

        // Gate 5 for an MIT trigger (PROTOCOL table): a buy below the last price, a sell above. At the last price it would
        // trigger at once: refused, use market.
        private static string MitSide(bool isBuy, double price, double last)
        {
            if (Math.Abs(price - last) < 1e-9) return "an MIT at the last price " + CbJson.Num(last) + " would trigger at once; use a market order";
            if (isBuy && !(price < last)) return "a buy MIT must be below the last price " + CbJson.Num(last);
            if (!isBuy && !(price > last)) return "a sell MIT must be above the last price " + CbJson.Num(last);
            return null;
        }

        // A new kind's extra keys, after gate 5 passed on the price. limitOffset and limitPrice go on a stopLimit only, exactly
        // one of them; the limit at or beyond the stop on the side that fills (a buy's at or above its stop, a sell's at or below).
        private static string NewKindProblem(string top, string kind, string root, double tick, bool isBuy, double stop, out double limit)
        {
            limit = 0;
            bool hasOff = Has(top, "limitOffset"), hasPx = Has(top, "limitPrice");
            if (kind != "stopLimit") return hasOff || hasPx ? "limitOffset and limitPrice go on a stopLimit order only" : null;
            if (hasOff == hasPx) return "a stopLimit order needs exactly one of limitOffset (whole ticks, 0 or more) or limitPrice";
            if (hasOff)
            {
                int off;
                if (Int(top, "limitOffset", out off) != 1 || off < 0) return "limitOffset must be a whole number of ticks, 0 or more";
                if (MaxBracketTicks > 0 && off > MaxBracketTicks) return "limitOffset must be at most " + MaxBracketTicks + " ticks (maxBracketTicks in config.txt)";
                limit = Round(isBuy ? stop + off * tick : stop - off * tick, tick);
                if (!(limit > 0)) return "limitOffset would put the limit at or below zero";
                return null;
            }
            if (Dec(top, "limitPrice", out limit) != 1) return "limitPrice must be a plain price";
            if (!(limit > 0) || !OnGrid(limit, tick)) return "limitPrice " + CbJson.Num(limit) + " is not on the " + CbJson.Num(tick) + " tick grid";
            double last;
            string stale = LastPrice(root, out last);
            if (stale != null) return stale;
            if (MaxTicksAway > 0 && Math.Abs(limit - last) > MaxTicksAway * tick + 1e-9)
                return "limitPrice is more than " + MaxTicksAway + " ticks from the last price " + CbJson.Num(last) + " (maxTicksAway in config.txt)";
            if (isBuy && limit < stop - 1e-9) return "a buy stop-limit's limit must be at or above its stop " + CbJson.Num(stop);
            if (!isBuy && limit > stop + 1e-9) return "a sell stop-limit's limit must be at or below its stop " + CbJson.Num(stop);
            return null;
        }

        // change on a ChartBridge stop-limit (an entry, or a strategy's stop leg) or a ChartBridge MIT entry. With both switches
        // off (and for orders placed elsewhere) v2's ChangeOrder rules stand: "stop-limit orders can only be moved in NinjaTrader".
        private static bool MovesNewKind(Order o)
        {
            if (o == null || !(o.Name ?? "").StartsWith("CB#", StringComparison.Ordinal)) return false;   // fix1: an order with no name is not ChartBridge's
            if (o.OrderType == OrderType.StopLimit) return (OrderTypesOn && IsEntryName(o.Name)) || (StrategiesOn && IsStrategyLeg(o.Name));
            return o.OrderType == OrderType.MIT && OrderTypesOn && IsEntryName(o.Name);
        }

        // A stop-limit moves its stop to price and keeps its limit the same number of ticks away; an MIT moves its trigger.
        // Gate 5 as for any move: the stop's side for a stop-limit (its limit too must pass maxTicksAway), the MIT's side.
        private static string MoveNewKind(Order o, string root, double price)
        {
            double tick = o.Instrument.MasterInstrument.TickSize;
            if (o.OrderType == OrderType.MIT)
            {
                string badMit = PriceProblem(root, tick, "mit", IsBuy(o), price);
                if (badMit != null) return badMit;
                o.StopPriceChanged = price;
                o.Account.Change(new[] { o });
                ChartBridgeServer.Log("order moved: " + o.Name + " to " + CbJson.Num(price) + " on " + o.Account.Name);
                return null;
            }
            string bad = PriceProblem(root, tick, "stop", IsBuy(o), price);
            if (bad != null) return bad;
            double limit = Round(o.LimitPrice + (price - o.StopPrice), tick), last;
            if (!(limit > 0)) return "the limit would be at or below zero";
            if (MaxTicksAway > 0 && LastPrice(root, out last) == null && Math.Abs(limit - last) > MaxTicksAway * tick + 1e-9)
                return "the limit would be more than " + MaxTicksAway + " ticks from the last price " + CbJson.Num(last) + " (maxTicksAway in config.txt)";
            o.StopPriceChanged = price;
            o.LimitPriceChanged = limit;
            o.Account.Change(new[] { o });
            ChartBridgeServer.Log("order moved: " + o.Name + " stop to " + CbJson.Num(price) + ", limit to " + CbJson.Num(limit) + " on " + o.Account.Name);
            return null;
        }

        // The order message's v3 fields: a stop-limit's limitPrice; by "strategy" and the leg's bucket.
        private static string V3OrderFields(Order o)
        {
            StringBuilder b = new StringBuilder();
            if (o.OrderType == OrderType.StopLimit && (OrderTypesOn || StrategiesOn)) b.Append(",\"limitPrice\":").Append(o.LimitPrice > 0 ? CbJson.Num(o.LimitPrice) : "null");
            string name = o.Name ?? "";
            if (!StrategiesOn) return b.ToString();   // switched off: the 0.3.8 order message
            bool agents = ChartBridgeAgents.AgentOfTag(TagOf(name)) != null || ChartBridgeAgents.IsManagedName(name);   // 0.7.0: an agent's managed entry is the agent's
            if (IsStrategyName(name)) { if (!agents) b.Append(",\"by\":\"strategy\""); }
            else
            {
                Match m = LegNameRx.Match(name);
                if (m.Success && m.Groups[6].Success) b.Append(agents ? "" : ",\"by\":\"strategy\"").Append(",\"bucket\":").Append(m.Groups[6].Value);
            }
            return b.ToString();
        }

        // ---------------------------------------------------------- Order Strategies: names
        //   entry "CB#1a2b3c4d sg s20" (market), "CB#1a2b3c4d atm sg s20" (resting), "... sg s20 sl" / "... sg s20 mit" (a stop-limit
        //         or MIT entry). Fix1 (F5): "s20" is the strategy's stop in ticks, so a fill whose strategy record is lost (managed.txt)
        //         still gets its protective stop from the order's own name. 0.4.0 before fix1 named it "sg" alone (still read).
        //         The longest name, "CB#1a2b3c4d atm sg s999999999 mit", is 33 characters, under v2's longest entry name
        //         ("CB#1a2b3c4d atm s999999999 t999999999 sl", 40).
        //   legs  "CB#1a2b3c4d stop f2 q1 p24990.25 k2", "CB#1a2b3c4d target f2 q1 p24990.25 k2" (LegNameRx, group 6 the bucket)
        //   exit  "CB#1a2b3c4d exit f2 q1 p24990.25 k2" (the stop had already traded)
        private static readonly Regex StrategyNameRx = new Regex("^CB#([0-9a-f]{8})( atm)? sg(?: s([1-9][0-9]{0,8}))?(?: (?:sl|mit)){0,1}$");   // fix1 (F5): " s20", the stop ticks
        private static readonly Regex TagRx = new Regex("^CB#([0-9a-f]{8}) ");

        // 0.7.0: an agent's entry with managed exits, "CB#1a2b3c4d ag:manrae s8 t16 mx" (ChartBridgeAgents.EntryRx with " mx"), is an
        // Order Strategy entry: its legs by bucket, its record in managed.txt, its restart by RecoverStrategy.
        private static bool IsStrategyName(string name) { return name != null && (StrategyNameRx.IsMatch(name) || ChartBridgeAgents.IsManagedName(name)); }

        // Fix1 (F5): the name part of a strategy entry: " sg s20" (the stop ticks; the kind's " sl" or " mit" follows).
        private static string StrategyNamePart(StratParams s) { return " sg s" + s.Stop.ToString(CultureInfo.InvariantCulture); }

        // Fix1 (F5): the stop ticks a strategy entry's name carries, or 0 (a name from before fix1, or not a strategy entry).
        private static int NamedStopTicks(string name)
        {
            Match m = StrategyNameRx.Match(name ?? "");
            int t;
            if (!m.Success && ChartBridgeAgents.IsManagedName(name)) { Match a = ChartBridgeAgents.EntryRx.Match(name); return int.TryParse(a.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out t) && t > 0 ? t : 0; }   // 0.7.0
            return m.Success && m.Groups[3].Success && int.TryParse(m.Groups[3].Value, NumberStyles.None, CultureInfo.InvariantCulture, out t) ? t : 0;
        }

        private static bool IsStrategyLeg(string name) { Match m = LegNameRx.Match(name ?? ""); return m.Success && m.Groups[6].Success; }

        // ---------------------------------------------------------- Order Strategies: the strategy sent with the entry
        private class StratParams
        {
            public string Name;
            public int Stop, StopLimit = -1;          // StopLimit -1: a stop-market; 0 or more: a stop-limit that many ticks beyond
            public int[] T = new int[0], Share = new int[0];
            public int BeAfter, BePlus;               // BeAfter 0: no breakeven
            public int TrailAfter, TrailBy, TrailStep; // TrailAfter 0: no trailing
            public int BarTrail, BarTrailOffset;      // BarTrail 0: no bar trail; else the last BarTrail completed bars of BarType
            public string BarType = "minute";         // Anthony 2026-11-01: "minute" (BarSize minutes) or "range" (BarSize ticks, NinjaTrader's Range)
            public int BarSize = 1, BarTrailStart;    // BarTrailStart: the open profit (ticks, as trailAfter) before it starts; 0 at once
            public string BarKey { get { return BarType + "|" + BarSize; } }
            public string Json;                       // the flat object, as sent (keys in the protocol's order)
            // 0.7.0 (an agent's plan only, never the page's): Counts, the contracts of each target but the last in fill order (the
            // first Counts[0] contracts filled go to t1, the next Counts[1] to t2, the rest to the last target), in place of shares;
            // FirstBe, once a bucket 1 target fills, every other pair's stop moves to its own fill price (the split's rule).
            public int[] Counts;
            public bool FirstBe;
            // 0.7.0 (an agent's plan only): StopAt, the stop at its own price (NaN: Stop ticks from each fill); TR, each target's R
            // from it (NaN: that target's T ticks from the fill); BeR, break-even's (NaN: BeAfter ticks). At each fill R is the
            // fill's distance to StopAt, at least one tick (StopLevel, TargetLevel, BeAfterOf).
            public double StopAt = double.NaN, BeR = double.NaN;
            public double[] TR;
            // 0.7.0, the live pieces 4 (an agent's plan only; Anthony 2026-12-03, "I want these 4 build and added"), each the engine's
            // own rule on the engine's own bars (EngBars): RangeTrail, the Range bar size of the Range trail (0: none) and RtBehind its
            // ticks behind a bar; AtrTrail, the minutes of the ATR trail's bars (1 or 5; 0: none) and AtrMult; FirstMinR and FirstCapR
            // (NaN: none) the first target at the nearest level, picked at the fill from FirstPrior (the prior day's levels) and the
            // session's own (the overnight, the initial balance, the VWAP, the developing POC); RestBare: the rest of a split has no
            // target (a trailed runner).
            public int RangeTrail, RtBehind, AtrTrail;
            public double AtrMult, FirstMinR = double.NaN, FirstCapR = double.NaN;
            public double[] FirstPrior;
            public bool RestBare;
            // 0.9.2 (Anthony 2026-12-18, "Teach ChartBridge exits"; an agent's plan only), each the engine's own rule on its own bars:
            // FirstSession, which of the session's own levels the nearest level reads (ONH, ONL, IBH, IBL, VWAP, dPOC; null: all six,
            // as 0.7.0), and t1MinR with one target alone (no split) is the whole target at the nearest level; Band, the minutes (1 or 5)
            // of the bars whose Bollinger middle is the one target, picked at each fill (none when not a tick beyond the fill);
            // EmaTrail, the minutes (1 or 5) of the EMA trail's bars and EmaLen its length (2 to 200): the first stop at the EMA at the
            // fill, at least EmaTrailMinTicks from it, then moved to each later bar's EMA.
            public string[] FirstSession;
            public int Band, EmaTrail, EmaLen;
            public bool AgentOnly { get { return Counts != null || FirstBe || !double.IsNaN(StopAt) || RangeTrail > 0 || AtrTrail > 0 || !double.IsNaN(FirstMinR) || RestBare || FirstSession != null || Band > 0 || EmaTrail > 0; } }
            public int Buckets { get { return T.Length + (RestBare ? 1 : 0); } }
            public int MaxTarget { get { return T.Length == 0 ? 0 : T.Max(); } }
        }

        private static readonly string[] StrategyKeys = { "name", "stop", "stopLimit", "t1", "t2", "t3", "t1Share", "t2Share", "t3Share", "beAfter", "bePlus", "trailAfter", "trailBy", "trailStep", "barTrail", "barTrailOffset", "barTrailType", "barTrailSize", "barTrailStart", "t1Qty", "t2Qty", "firstBe", "stopAt", "t1R", "t2R", "t3R", "beR", "rangeTrail", "rangeBehind", "atrTrail", "atrMult", "t1MinR", "t1CapR", "t1Prior", "restBare", "t1Session", "t1Band", "emaTrail", "emaLength" };   // 0.7.0: t1Qty, t2Qty, firstBe, stopAt and the R levels (an agent's plan only: PlaceOrderLocked refuses them from the page); 0.9.2: t1Session, t1Band, emaTrail, emaLength (an agent's plan only)
        public const int BarTrailMax = 50, BarTrailOffsetMax = 100, BarRangeMax = 400, BarStartMax = 2000;
        // minute bars: sizes that divide the hour, so a bar's edges are the same from the clock and from the 18:00 ET session open
        // (NinjaTrader aligns minute bars to the session's start); other sizes are a question for Anthony
        public static readonly int[] BarMinuteSizes = { 1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30, 60 };
        private static readonly Regex StrategyRx = new Regex("\"strategy\"\\s*:\\s*\\{([^{}\\[\\]]*)\\}");

        // OnMessage, for an order with strategies on: the strategy object is cut out of the message (as TopLevel cuts the
        // bracket), so the rest is checked by gate 8 as before. Strict: a flat object, once, and never with a bracket.
        private static string CutStrategy(ref string text, out string body)
        {
            body = null;
            if (text.IndexOf('\\') >= 0 || !Has(text, "strategy")) return null;   // TopLevel refuses the escape; no strategy: v2's path
            if (Has(text, "bracket")) return "bracket and strategy on one order are refused: send one of them";
            Match m = StrategyRx.Match(text);
            if (!m.Success) return "strategy must be a flat object like {\"name\":\"Scalp\",\"stop\":16,\"t1\":8,\"t1Share\":100}";
            string rest = text.Remove(m.Index, m.Length);
            if (Has(rest, "strategy")) return "message has a key twice";
            body = m.Groups[1].Value;
            text = rest;
            return null;
        }

        // 0.7.0: "true" or "false" for a key holding exactly that literal, else null.
        private static string BoolText(string body, string key)
        {
            Match m = Regex.Match(body, "\"" + Regex.Escape(key) + "\"\\s*:\\s*(true|false)\\s*[,}]");
            return m.Success ? m.Groups[1].Value : null;
        }

        // 1 = a plain whole number, 2 = null, 0 = absent, -1 = anything else.
        private static int WholeOrNull(string body, string key, out int v)
        {
            v = 0;
            if (!Has(body, key)) return 0;
            if (IsNull(body, key)) return 2;
            return Int(body, key, out v) == 1 ? 1 : -1;
        }

        // A whole number at least min, or null with why (naming the key). Absent: present = false.
        private static string Ticks(string body, string key, int min, bool required, out int v, out bool present)
        {
            int h = WholeOrNull(body, key, out v);
            present = h != 0;
            if (h == 0) return required ? key + " is required (a whole number of ticks, " + min + " or more)" : null;
            if (h != 1 || v < min) return key + " must be a whole number of ticks, " + min + " or more";
            if (MaxBracketTicks > 0 && v > MaxBracketTicks) return key + " must be at most " + MaxBracketTicks + " ticks (maxBracketTicks in config.txt)";
            return null;
        }

        // Every rule of PROTOCOL "Order Strategies", the table. Null, or why (naming the key).
        private static string ParseStrategy(string body, out StratParams s)
        {
            s = null;
            if (body.IndexOf('{') >= 0 || body.IndexOf('[') >= 0) return "strategy must be a flat object (no object or list inside)";
            if (Duplicate("{" + body + "}")) return "strategy has a key twice";
            string odd = Unknown("{" + body + "}", StrategyKeys);
            if (odd != null) return "unknown key \"" + odd + "\" in strategy";
            StratParams r = new StratParams();
            string t = "{" + body + "}";
            // name: 1 to 40 printable characters; for the log and the page, never in an order name
            r.Name = Str(t, "name");
            if (r.Name == null || r.Name.Length < 1 || r.Name.Length > 40 || r.Name.Any(ch => ch < 0x20)) return "name must be a string of 1 to 40 characters";
            bool p;
            int v;
            // stop: required, 1 or more; the stop always sits at the broker
            string why = Ticks(t, "stop", 1, true, out r.Stop, out p);
            if (why != null) return why + (p ? "" : ": the stop always sits at the broker");
            // stopLimit: null or absent a stop-market; a number, 0 or more, a stop-limit that far beyond the stop
            int h = WholeOrNull(t, "stopLimit", out v);
            if (h == 1)
            {
                if (v < 0) return "stopLimit must be a whole number of ticks, 0 or more, or null";
                if (MaxBracketTicks > 0 && v > MaxBracketTicks) return "stopLimit must be at most " + MaxBracketTicks + " ticks (maxBracketTicks in config.txt)";
                r.StopLimit = v;
            }
            else if (h == -1) return "stopLimit must be a whole number of ticks, 0 or more, or null";
            // t1..t3 in order (t2 needs t1, t3 needs t2), each with its share; the shares add up to exactly 100
            // 0.7.0 (an agent's plan): or by count, t1Qty (and t2Qty) for every target but the last, which takes the rest; never both
            bool counts = Has(t, "t1Qty") || Has(t, "t2Qty");
            int bare = Has(t, "restBare") && BoolText(t, "restBare") == "true" ? 1 : 0;   // 0.7.0: a split's bare rest is a bucket (checked below)
            List<int> ts = new List<int>(), shares = new List<int>(), qtys = new List<int>();
            for (int k = 1; k <= 3; k++)
            {
                int tk, sk;
                bool hasT, hasS;
                why = Ticks(t, "t" + k, 1, false, out tk, out hasT);
                if (why != null) return why;
                int hs = WholeOrNull(t, "t" + k + "Share", out sk);
                hasS = hs != 0;
                if (hasT && ts.Count != k - 1) return "t" + k + " needs t" + (k - 1) + " (targets go in order)";
                if (counts)
                {
                    if (hasS) return "t" + k + "Share and t1Qty are refused together: targets by share or by count";
                    if (!hasT) continue;
                    ts.Add(tk);
                    continue;
                }
                if (hasT && !hasS) return "t" + k + "Share is required with t" + k + " (a whole percent from 1 to 100)";
                if (!hasT && hasS) return "t" + k + "Share without t" + k + " is refused";
                if (!hasT) continue;
                if (hs != 1 || sk < 1 || sk > 100) return "t" + k + "Share must be a whole percent from 1 to 100";
                ts.Add(tk); shares.Add(sk);
            }
            if (counts)
            {
                if (ts.Count + bare < 2) return "t1Qty needs two targets or more (the last target takes the rest)";
                for (int k = 1; k <= 3; k++)
                {
                    int q, hq = WholeOrNull(t, "t" + k + "Qty", out q);
                    if (k < ts.Count + bare) { if (hq != 1 || q < 1) return "t" + k + "Qty must be a whole number of contracts, 1 or more"; qtys.Add(q); }
                    else if (hq != 0) return "t" + k + "Qty is refused: the last target takes the rest";
                }
                for (int k = 1; k < ts.Count; k++) if (ts[k] <= ts[k - 1]) return "targets by count go outward: t" + (k + 1) + " beyond t" + k;
                r.Counts = qtys.ToArray();
                shares = ts.Select(x => 0).ToList();   // no shares: the counts decide (Allocate is never asked)
            }
            else if (ts.Count > 0 && shares.Sum() != 100) return "the target shares add up to " + shares.Sum() + "; they must add up to 100";
            r.T = ts.ToArray(); r.Share = shares.ToArray();
            if (Has(t, "firstBe"))
            {
                string fb = BoolText(t, "firstBe");
                if (fb == null) return "firstBe must be true or false";
                r.FirstBe = fb == "true";
                if (r.FirstBe && r.T.Length + bare < 2) return "firstBe needs two targets or more (the others' stops move when the first fills)";
            }
            // breakeven: both or neither; beAfter 1 or more, bePlus 0 or more and below beAfter
            bool hasA, hasP;
            why = Ticks(t, "beAfter", 1, false, out r.BeAfter, out hasA);
            if (why != null) return why;
            why = Ticks(t, "bePlus", 0, false, out r.BePlus, out hasP);
            if (why != null) return why;
            if (hasA != hasP) return "beAfter and bePlus go together (both or neither)";
            if (hasA && r.BePlus >= r.BeAfter) return "bePlus must be below beAfter";
            if (hasA && r.FirstBe) return "beAfter and firstBe are refused together: one break-even rule";   // 0.7.0
            // 0.7.0: stopAt (a price above 0) and the levels in R from it (each above 0, at most 100, beside its own tick field)
            double dv;
            int hp = Dec(t, "stopAt", out dv);
            if (hp == -1 || (hp == 1 && !(dv > 0))) return "stopAt must be a price above 0";
            if (hp == 1) r.StopAt = dv;
            double[] tr = new double[r.T.Length];
            bool anyR = false;
            for (int k = 1; k <= 3; k++)
            {
                int hr = Dec(t, "t" + k + "R", out dv);
                if (hr == 0) { if (k <= tr.Length) tr[k - 1] = double.NaN; continue; }
                if (hr != 1 || !(dv > 0) || dv > 100) return "t" + k + "R must be a number above 0 and at most 100";
                if (k > r.T.Length) return "t" + k + "R needs t" + k;
                tr[k - 1] = dv; anyR = true;
            }
            for (int k = 1; k < tr.Length; k++) if (!double.IsNaN(tr[k]) && !double.IsNaN(tr[k - 1]) && !(tr[k] > tr[k - 1])) return "targets in R go outward: t" + (k + 1) + "R beyond t" + k + "R";
            int hb2 = Dec(t, "beR", out dv);
            if (hb2 == -1 || (hb2 == 1 && (!(dv > 0) || dv > 100))) return "beR must be a number above 0 and at most 100";
            if (hb2 == 1 && !hasA) return "beR needs beAfter";
            if (hb2 == 1 && r.BePlus != 0) return "beR moves the stop to its fill: bePlus must be 0";
            if (hb2 == 1) r.BeR = dv;
            if ((anyR || hb2 == 1) && hp != 1) return "t1R, t2R, t3R and beR need stopAt (R is the fill's distance to the stop's price)";
            if (anyR) r.TR = tr;
            // 0.7.0, the live pieces 4: the Range trail, the ATR trail, the first target at the nearest level, a bare rest
            int hrt = WholeOrNull(t, "rangeTrail", out r.RangeTrail), hrb = WholeOrNull(t, "rangeBehind", out r.RtBehind);
            if (hrt != 0 && (hrt != 1 || r.RangeTrail != 40)) return "rangeTrail must be 40 (ChartBridge builds the engine's own Range bars of 40 ticks only)";
            if (hrb != 0 && (hrb != 1 || r.RtBehind < 0 || r.RtBehind > BarTrailOffsetMax)) return "rangeBehind must be a whole number of ticks from 0 to " + BarTrailOffsetMax;
            if ((hrt != 0) != (hrb != 0)) return "rangeTrail and rangeBehind go together (both or neither)";
            int hat = WholeOrNull(t, "atrTrail", out r.AtrTrail);
            if (hat != 0 && (hat != 1 || (r.AtrTrail != 1 && r.AtrTrail != 5))) return "atrTrail must be 1 or 5 (the minutes of its bars)";
            int ham = Dec(t, "atrMult", out dv);
            if (ham == -1 || (ham == 1 && (!(dv > 0) || dv > 100))) return "atrMult must be a number above 0 and at most 100";
            if ((hat != 0) != (ham == 1)) return "atrTrail and atrMult go together (both or neither)";
            if (ham == 1) r.AtrMult = dv;
            if (r.RangeTrail > 0 && r.AtrTrail > 0) return "rangeTrail and atrTrail are refused together: one trail per strategy";
            if (r.RangeTrail > 0 && !r.FirstBe && !hasA) return "rangeTrail needs beAfter (its arm) or a split's firstBe";
            if (r.AtrTrail > 0 && (r.FirstBe || hasA)) return "atrTrail goes on a strategy without a split or a break-even (the engine's ATR trail alone)";
            int hmn = Dec(t, "t1MinR", out dv);
            if (hmn == -1) return "t1MinR must be a number of 0 or more";
            if (hmn == 1) r.FirstMinR = dv;
            int hcp = Dec(t, "t1CapR", out dv);
            if (hcp == -1 || (hcp == 1 && (!(dv > 0) || dv > 100))) return "t1CapR must be a number above 0 and at most 100";
            if (hcp == 1) r.FirstCapR = dv;
            if ((hmn == 1) != (hcp == 1)) return "t1MinR and t1CapR go together (both or neither)";
            if (Has(t, "t1Prior"))
            {
                string pr = Str(t, "t1Prior");
                if (pr == null || !Regex.IsMatch(pr, "^([0-9]{1,9}(\\.[0-9]{1,10}){0,1}(;[0-9]{1,9}(\\.[0-9]{1,10}){0,1}){0,9}){0,1}$")) return "t1Prior must be up to ten prices joined by ;";
                r.FirstPrior = pr.Length == 0 ? new double[0] : pr.Split(';').Select(x => double.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            }
            // 0.9.2: or one target alone (no split): the whole target at the nearest level
            bool oneTarget = r.T.Length == 1 && r.Counts == null && !r.FirstBe;
            if (hmn == 1 && (r.FirstPrior == null || !(r.FirstBe || oneTarget))) return "t1MinR and t1CapR need t1Prior, and firstBe (a split's first target) or one target alone (t1 at t1Share 100)";
            if (hmn != 1 && r.FirstPrior != null) return "t1Prior needs t1MinR and t1CapR";
            if (hmn == 1 && oneTarget && anyR) return "t1R and t1MinR are refused together: one target";   // 0.9.2
            if (Has(t, "t1Session"))   // 0.9.2
            {
                string ss = Str(t, "t1Session");
                if (ss == null || !SessionLevelsRx.IsMatch(ss)) return "t1Session must be names joined by ; from ONH, ONL, IBH, IBL, VWAP and dPOC (\"\" for none)";
                if (hmn != 1) return "t1Session needs t1MinR, t1CapR and t1Prior";
                r.FirstSession = ss.Length == 0 ? new string[0] : ss.Split(';').Distinct().ToArray();
            }
            // 0.9.2: the middle band target, one target alone
            int hbd = WholeOrNull(t, "t1Band", out r.Band);
            if (hbd != 0 && (hbd != 1 || (r.Band != 1 && r.Band != 5))) return "t1Band must be 1 or 5 (the minutes of the bars of its middle band)";
            if (r.Band > 0 && !oneTarget) return "t1Band goes on one target alone (t1 at t1Share 100, no split)";
            if (r.Band > 0 && (anyR || hmn == 1)) return "t1Band is refused with t1R and t1MinR: one target";
            if (Has(t, "restBare"))
            {
                string rb = BoolText(t, "restBare");
                if (rb == null) return "restBare must be true or false";
                r.RestBare = rb == "true";
                if (r.RestBare && (!r.FirstBe || r.RangeTrail <= 0 || r.Counts == null)) return "restBare needs t1Qty, firstBe and rangeTrail (a split's runner the Range trail moves)";
            }
            // 0.9.2: the EMA trail, alone: no target, no split, no break-even, no other trail, its first stop its own (never stopAt)
            int het = WholeOrNull(t, "emaTrail", out r.EmaTrail), hel = WholeOrNull(t, "emaLength", out r.EmaLen);
            if (het != 0 && (het != 1 || (r.EmaTrail != 1 && r.EmaTrail != 5))) return "emaTrail must be 1 or 5 (the minutes of its bars)";
            if (hel != 0 && (hel != 1 || r.EmaLen < EmaLenMin || r.EmaLen > EmaLenMax)) return "emaLength must be a whole number of bars from " + EmaLenMin + " to " + EmaLenMax;
            if ((het != 0) != (hel != 0)) return "emaTrail and emaLength go together (both or neither)";
            if (r.EmaTrail > 0 && (r.T.Length > 0 || r.FirstBe || hasA || r.RangeTrail > 0 || r.AtrTrail > 0 || hp == 1))
                return "emaTrail goes alone: no target, no split, no break-even, no Range or ATR trail and no stopAt (the EMA trail places its own first stop)";
            // trailing: all three or none, each 1 or more
            bool ha, hb, hc;
            why = Ticks(t, "trailAfter", 1, false, out r.TrailAfter, out ha);
            if (why != null) return why;
            why = Ticks(t, "trailBy", 1, false, out r.TrailBy, out hb);
            if (why != null) return why;
            why = Ticks(t, "trailStep", 1, false, out r.TrailStep, out hc);
            if (why != null) return why;
            if (!(ha == hb && hb == hc)) return "trailAfter, trailBy and trailStep go together (all three or none)";
            // the bar trail: barTrail (1 to 50 bars) and barTrailOffset (0 to 100 ticks) together; never with the tick trail
            int hn = WholeOrNull(t, "barTrail", out r.BarTrail), ho = WholeOrNull(t, "barTrailOffset", out r.BarTrailOffset);
            if (hn != 0 && (hn != 1 || r.BarTrail < 1 || r.BarTrail > BarTrailMax)) return "barTrail must be a whole number of bars from 1 to " + BarTrailMax;
            if (ho != 0 && (ho != 1 || r.BarTrailOffset < 0 || r.BarTrailOffset > BarTrailOffsetMax)) return "barTrailOffset must be a whole number of ticks from 0 to " + BarTrailOffsetMax;
            if ((hn != 0) != (ho != 0)) return "barTrail and barTrailOffset go together (both or neither)";
            if (hn != 0 && MaxBracketTicks > 0 && r.BarTrailOffset > MaxBracketTicks) return "barTrailOffset must be at most " + MaxBracketTicks + " ticks (maxBracketTicks in config.txt)";
            if (hn != 0 && ha) return "barTrail and trailAfter are refused together: one trail per strategy";
            // the bar type and size (Anthony 2026-11-01: "any bar timeframe"), both or neither (neither: 1 minute bars, as the first
            // build of the bar trail), and the optional start (open profit in ticks, as trailAfter)
            bool ht = Has(t, "barTrailType");
            string ty = ht ? Str(t, "barTrailType") : null;
            int hz = WholeOrNull(t, "barTrailSize", out r.BarSize), hst = WholeOrNull(t, "barTrailStart", out r.BarTrailStart);
            if ((ht || hz != 0 || hst != 0) && hn == 0) return "barTrailType, barTrailSize and barTrailStart need barTrail";
            if (ht && ty != "minute" && ty != "range") return "barTrailType must be \"minute\" or \"range\"";
            if (hz != 0 && hz != 1) return "barTrailSize must be a whole number";
            if (ht != (hz != 0)) return "barTrailType and barTrailSize go together (both or neither)";
            if (!ht) { r.BarType = "minute"; r.BarSize = 1; }
            else
            {
                r.BarType = ty;
                if (ty == "minute" && Array.IndexOf(BarMinuteSizes, r.BarSize) < 0) return "barTrailSize for minute bars must be 1, 2, 3, 4, 5, 6, 10, 12, 15, 20, 30 or 60";
                if (ty == "range" && (r.BarSize < 1 || r.BarSize > BarRangeMax)) return "barTrailSize for range bars must be a whole number of ticks from 1 to " + BarRangeMax;
            }
            if (hst != 0 && (hst != 1 || r.BarTrailStart < 0 || r.BarTrailStart > BarStartMax)) return "barTrailStart must be a whole number of ticks from 0 to " + BarStartMax;
            if (hst != 0 && MaxBracketTicks > 0 && r.BarTrailStart > MaxBracketTicks) return "barTrailStart must be at most " + MaxBracketTicks + " ticks (maxBracketTicks in config.txt)";
            if ((r.RangeTrail > 0 || r.AtrTrail > 0) && (ha || hn != 0)) return "rangeTrail and atrTrail are refused with trailAfter or barTrail: one trail per strategy";   // 0.7.0
            if (r.EmaTrail > 0 && (ha || hn != 0)) return "emaTrail is refused with trailAfter or barTrail: one trail per strategy";   // 0.9.2
            r.Json = StrategyJson(r);
            s = r;
            return null;
        }

        private static string DecText(double v) { return v.ToString("0.##########", CultureInfo.InvariantCulture); }   // 0.7.0: as Dec reads it back
        // 0.9.2: the session's own levels a nearest level may read, by name (t1Session; "" none)
        private static readonly Regex SessionLevelsRx = new Regex("^((ONH|ONL|IBH|IBL|VWAP|dPOC)(;(ONH|ONL|IBH|IBL|VWAP|dPOC)){0,5}){0,1}$");
        // 0.9.2: the EMA trail's lengths, and its least first stop (teststudio/spec.py TRAIL_MIN_TICKS: the live runner's least stop)
        public const int EmaLenMin = 2, EmaLenMax = 200, EmaTrailMinTicks = 8;
        public const int BandLength = 20;   // 0.9.2: the Bollinger bands' length (teststudio/spec.py BAND_LENGTH, chart-engine's STUDY_DEFAULTS)
        // 0.9.2: x to the tick away from a trade (down for a long's stop, up for a short's), teststudio/engine.py _tick_away
        internal static double TickAway(double x, bool buy, double tick)
        {
            const double eps = 1e-9;
            double q = x / tick;
            return Math.Round((buy ? Math.Floor(q + eps) : Math.Ceiling(q - eps)) * tick, 10);
        }
        // 0.9.2: the EMA trail's first stop at a fill (teststudio/engine.py _trail_first): the EMA at the last bar ended by the fill's
        // trade (NaN: not known), to the tick away from the trade, but never nearer the fill than EmaTrailMinTicks: a long's the lower
        // of the two, a short's the higher (an EMA not known, or on the wrong side, gives exactly that least distance).
        internal static double EmaFirstStop(double fill, bool buy, double ema, double tick)
        {
            double least = Math.Round(buy ? fill - EmaTrailMinTicks * tick : fill + EmaTrailMinTicks * tick, 10);
            if (double.IsNaN(ema)) return least;
            double at = TickAway(ema, buy, tick);
            return buy ? Math.Min(at, least) : Math.Max(at, least);
        }
        // 0.9.2: the middle band target at a fill (teststudio/engine.py _target_price, band_mid): the middle (NaN: not known) rounded
        // to the tick a half up (botlab/levels.py round_to), when at least one tick beyond the fill; else NaN (no target).
        internal static double BandTarget(double fill, bool buy, double mid, double tick)
        {
            if (double.IsNaN(mid)) return double.NaN;
            double at = Math.Round(Math.Floor(mid / tick + 0.5) * tick, 10);
            return (buy ? at - fill : fill - at) >= tick - 1e-9 ? at : double.NaN;
        }

        // 0.7.0: the stop at a price and the levels in R from it (Anthony 2026-12-03, "At the backtest's prices"). A fill's R: its
        // distance to StopAt, at least one tick. The stop: StopAt on its tick, the loose side (Snap: a long's down, a short's up), which a
        // trade reaches exactly when it reaches StopAt. A target: R times TR from the fill, a fraction of a tick to the tick beyond (away
        // from the entry), which a trade passes exactly when it passes the level. Break-even: the whole ticks a trade must be in the
        // trade's favour to be at least BeR times R. Without StopAt each is the strategy's ticks from the fill, as before.
        private static double RiskOf(StratParams s, double fill, bool buy, double tick) { return double.IsNaN(s.StopAt) ? s.Stop * tick : Math.Max(buy ? fill - s.StopAt : s.StopAt - fill, tick); }   // 0.7.0: a stop in ticks: that distance
        private static int RTicks(double r, double risk, double tick) { return Math.Max(1, (int)Math.Ceiling(r * risk / tick - 1e-9)); }
        private static double StopLevel(StratParams s, double fill, bool buy, double tick)
        {
            if (double.IsNaN(s.StopAt)) return Round(buy ? fill - s.Stop * tick : fill + s.Stop * tick, tick);
            return Snap(s.StopAt, tick, buy);
        }
        // 0.7.0, the live pieces 4: the first target at the nearest level (teststudio/leveltarget.py _pick, ported): of the
        // candidates strictly beyond the fill, each one's price 2 ticks in front of it on the tick, counted only when more than 1
        // tick beyond the fill and at least minR R from it; the nearest (by the level's own price) when nearer than capR R, else
        // the fill plus capR R (to the tick beyond, as every R target). R is the fill's distance to StopAt (at least one tick).
        internal static double PickFirst(double fill, bool buy, double risk, IEnumerable<double> levels, double minR, double capR, double tick)
        {
            const double eps = 1e-9;
            int sg = buy ? 1 : -1;
            double cap = fill + sg * capR * risk, bestLv = double.NaN, bestLt = double.NaN;
            foreach (double lv in levels)
            {
                double lt;
                if (sg > 0)
                {
                    if (!(lv > fill + eps)) continue;
                    lt = Math.Floor((lv - 2 * tick) / tick + eps) * tick;
                    if (!(lt > fill + tick + eps) || lt - fill < minR * risk - eps) continue;
                }
                else
                {
                    if (!(lv < fill - eps)) continue;
                    lt = Math.Ceiling((lv + 2 * tick) / tick - eps) * tick;
                    if (!(lt < fill - tick - eps) || fill - lt < minR * risk - eps) continue;
                }
                if (double.IsNaN(bestLv) || sg * (lv - bestLv) < 0) { bestLv = lv; bestLt = lt; }
            }
            if (!double.IsNaN(bestLt) && sg * (bestLt - cap) < -eps) return Round(bestLt, tick);
            return Round(fill + sg * RTicks(capR, risk, tick) * tick, tick);   // the cap, to the tick beyond (a trade passes it exactly when it passes the cap)
        }

        private static double TargetLevel(StratParams s, int i, double fill, bool buy, double tick)
        {
            int n = s.TR != null && i < s.TR.Length && !double.IsNaN(s.TR[i]) ? RTicks(s.TR[i], RiskOf(s, fill, buy, tick), tick) : s.T[i];
            return Round(buy ? fill + n * tick : fill - n * tick, tick);
        }
        private static int BeAfterOf(StratParams s, double fill, bool buy, double tick)
        {
            return double.IsNaN(s.BeR) || double.IsNaN(s.StopAt) ? s.BeAfter : RTicks(s.BeR, RiskOf(s, fill, buy, tick), tick);
        }

        private static string StrategyJson(StratParams s)
        {
            StringBuilder b = new StringBuilder("{\"name\":").Append(CbJson.Str(s.Name)).Append(",\"stop\":").Append(s.Stop)
                .Append(",\"stopLimit\":").Append(s.StopLimit >= 0 ? s.StopLimit.ToString(CultureInfo.InvariantCulture) : "null");
            for (int k = 0; k < s.T.Length; k++)
            {
                b.Append(",\"t").Append(k + 1).Append("\":").Append(s.T[k]);
                if (s.Counts == null) b.Append(",\"t").Append(k + 1).Append("Share\":").Append(s.Share[k]);
                else if (k < s.Counts.Length) b.Append(",\"t").Append(k + 1).Append("Qty\":").Append(s.Counts[k]);   // 0.7.0
            }
            if (s.FirstBe) b.Append(",\"firstBe\":true");   // 0.7.0
            if (!double.IsNaN(s.StopAt)) b.Append(",\"stopAt\":").Append(DecText(s.StopAt));   // 0.7.0
            if (s.TR != null) for (int k = 0; k < s.TR.Length; k++) if (!double.IsNaN(s.TR[k])) b.Append(",\"t").Append(k + 1).Append("R\":").Append(DecText(s.TR[k]));
            if (!double.IsNaN(s.BeR)) b.Append(",\"beR\":").Append(DecText(s.BeR));
            if (s.RangeTrail > 0) b.Append(",\"rangeTrail\":").Append(s.RangeTrail).Append(",\"rangeBehind\":").Append(s.RtBehind);   // 0.7.0, pieces 4
            if (s.AtrTrail > 0) b.Append(",\"atrTrail\":").Append(s.AtrTrail).Append(",\"atrMult\":").Append(DecText(s.AtrMult));
            if (!double.IsNaN(s.FirstMinR))
                b.Append(",\"t1MinR\":").Append(DecText(s.FirstMinR)).Append(",\"t1CapR\":").Append(DecText(s.FirstCapR))
                 .Append(",\"t1Prior\":").Append(CbJson.Str(string.Join(";", s.FirstPrior.Select(DecText))));
            if (s.FirstSession != null) b.Append(",\"t1Session\":").Append(CbJson.Str(string.Join(";", s.FirstSession)));   // 0.9.2
            if (s.Band > 0) b.Append(",\"t1Band\":").Append(s.Band);
            if (s.EmaTrail > 0) b.Append(",\"emaTrail\":").Append(s.EmaTrail).Append(",\"emaLength\":").Append(s.EmaLen);
            if (s.RestBare) b.Append(",\"restBare\":true");
            if (s.BeAfter > 0) b.Append(",\"beAfter\":").Append(s.BeAfter).Append(",\"bePlus\":").Append(s.BePlus);
            if (s.TrailAfter > 0) b.Append(",\"trailAfter\":").Append(s.TrailAfter).Append(",\"trailBy\":").Append(s.TrailBy).Append(",\"trailStep\":").Append(s.TrailStep);
            if (s.BarTrail > 0)
            {
                b.Append(",\"barTrail\":").Append(s.BarTrail).Append(",\"barTrailOffset\":").Append(s.BarTrailOffset)
                 .Append(",\"barTrailType\":").Append(CbJson.Str(s.BarType)).Append(",\"barTrailSize\":").Append(s.BarSize);
                if (s.BarTrailStart > 0) b.Append(",\"barTrailStart\":").Append(s.BarTrailStart);
            }
            return b.Append('}').ToString();
        }

        // ---------------------------------------------------------- the allocation rule (one rule, here and in Merge)
        // q contracts over shares s1..sn (percent, adding up to 100): each target gets floor(q * s / 100); the contracts left
        // over go one each to the targets with the largest remainders, a tie to the later target. The total is exactly q.
        // A target that gets 0 is dropped for that increment (the caller skips it).
        // 3 at 33/33/34: 1/1/1. 1 at 50/50: 0/1. 5 at 50/30/20: 2/2/1.
        // Integration: Merge (lane B4) uses this same rule. Its one addition (lead's default): when a bucket of the first leg is
        // gone, the position is allocated over the buckets left, by their shares out of their sum; so the divisor is the sum of
        // the shares given (100 for a whole strategy, so nothing changes here), and a bucket with no share never gets a contract.
        public static int[] Allocate(int q, int[] shares)
        {
            int n = shares.Length, total = 0;
            for (int i = 0; i < n; i++) total += Math.Max(0, shares[i]);
            int[] got = new int[n];
            long[] rem = new long[n];
            if (total <= 0 || q <= 0) return got;
            int sum = 0;
            for (int i = 0; i < n; i++)
            {
                long p = (long)q * Math.Max(0, shares[i]);
                got[i] = (int)(p / total);
                rem[i] = shares[i] > 0 ? p % total : -1;   // no share: never a remainder contract
                sum += got[i];
            }
            for (int left = q - sum; left > 0; left--)
            {
                int best = -1;
                for (int i = 0; i < n; i++) if (rem[i] >= 0 && (best < 0 || rem[i] >= rem[best])) best = i;   // >=: a tie goes to the later target
                if (best < 0) break;   // never: fewer contracts are left over than buckets with a share
                got[best]++;
                rem[best] = -1;        // at most one extra each
            }
            return got;
        }

        // 0.7.0 (an agent's split): the contracts of this increment by count in fill order. The first `counts[0]` contracts the entry
        // fills go to bucket 1, the next `counts[1]` to bucket 2, every contract after them to the last bucket. What earlier increments
        // already gave each bucket is read from the legs' names (every leg of the tag the account lists, done or working, one per fill
        // mark and bucket), so a part fill, a restart in between, or a stop that had already traded never gives a bucket more.
        private static int[] AllocateInOrder(int q, int[] counts, int buckets, Account a, string tag)
        {
            int[] had = new int[buckets], got = new int[buckets];
            HashSet<string> seen = new HashSet<string>();
            foreach (RLeg l in LegsOf(a, tag))
                if (l.K >= 1 && l.K <= buckets && seen.Add(l.F + "|" + l.K)) had[l.K - 1] += l.Q;
            int left = q;
            for (int k = 0; k < buckets - 1 && left > 0; k++)
            {
                int take = Math.Max(0, Math.Min(left, counts[k] - had[k]));
                got[k] = take; left -= take;
            }
            got[buckets - 1] += left;
            return got;
        }

        // ---------------------------------------------------------- managed entries
        private class MPair
        {
            public int K, F, Qty;                 // bucket, fill mark (the entry's filled count after the increment), contracts
            public double Fill, Best;             // the increment's fill price, the best price since
            public Order Stop, Target;
            public bool Be, Trailing, Halted;     // Halted: a second move was rejected; the stop stays and is not moved again
            public int Rejects;                   // fix1: moves NinjaTrader rejected (the first is tried once more on the next eligible move)
            public double LastMoveMs = double.MinValue, Pending, PendingAt;   // Pending: the level a move was sent to (0: none)
            public double BarLevel;               // the bar trail's level from the last bar close (0: none yet); only ever tightens
            public bool RtArmed;                  // 0.7.0: the Range trail is armed (the engine's arm: 1R, or the split's first off)
            public double TrailBest;              // 0.7.0: the ATR trail's best price: from the last trade at the fill (the engine's: from the fill's own trade), each trade since
            public double SinceEt;                // 0.7.0: after a restart, when its saved best was saved (New York wall seconds; 0: not known)
            public double SavedBest = double.NaN; // 0.7.0 (the review, B1): after a restart, the best price managed.txt gave back
            public bool ReplayArmed;              // 0.7.0 (the review, B1): the Range trail armed in the rebuild's catch-up (from its own trades)
            public double FillEt;                 // 0.7.0: New York wall seconds when ChartBridge placed this pair (the ATR trail's first bar ends after it)
            public double TrailWant;              // 0.7.0: the Range or ATR trail's level due at its trade or bar (0: none), sent as soon as allowed
            public bool NotOpenSaid;              // review LOW 4: a move let go as the position is not open was logged (once until one is sent)
        }

        private class MEntry
        {
            public string Tag, Root, State = "waiting", Text;
            public Account Account;
            public Instrument Instrument;
            public bool Buy, NoMoves;             // NoMoves: unmanaged (a restart could not resume), or Flatten was sent
            public StratParams S;                    // null: its parameters could not be read after a restart
            public Order Entry;
            public readonly List<MPair> Pairs = new List<MPair>();
            public bool Announced;                // the done message went out
            public bool Quiet;                    // recovered with nothing working and nothing to wait for: not told to the page
            public bool Paused;                   // PauseStrategies (Merge's swap freezes breakeven and trailing on its account and root)
            public bool Merged;                   // fix1 (F4): a Merge swap ran on its position; saved in managed.txt ("merged"), so a restart never resumes it
            public int NameStop;                  // fix1 (F5): the stop ticks the entry's name carries (recovery when S is lost), 0 for none
            public bool BarEnded;                 // the bar trail ended at the session close (Anthony 2026-11-01): it never moves the stop again; saved in managed.txt ("barEnded")
            public long Session;                  // the session (SessionDay) the entry first filled in, 0 when not known; saved in managed.txt ("session:<day>")
            public bool SessionGuessed;           // 1.42: Session is the clock's or the latest trade's (no execution listed at the fill): its execution may correct it
            public string BarSaid;                // the bar trail's state the pages were last told (BarStateLocked's literal)
            public bool FirstOff;                 // 0.7.0 (firstBe): a bucket 1 target filled: every other pair's stop goes to its own fill
            public double FirstOffEt = double.NaN; // 0.7.0 (the review, S2): that target's execution time (New York wall seconds), NaN until known
            public double FirstTargetPx = double.NaN; // 0.7.0 (the review, R3): that target's price
            public bool FirstOffBarsDone;         // 0.7.0: the Range bars since it were given to the runner's trail (once)
            public bool TrailLostSaid;            // 0.7.0 (the review, N3): the Warn that its trail's bars are lost went out (once until held again)
            public bool BandSaid;                 // 0.9.2: its middle band gave a fill no target, said once in the Output window
        }

        // StratLock guards the records and managed.txt's memory. It is a leaf: nothing else is locked and nothing is sent
        // while it is held, so NinjaTrader's market data thread (StrategyTrade) never waits on the order code.
        private static readonly object StratLock = new object();
        private static readonly Dictionary<string, MEntry> ManagedByTag = new Dictionary<string, MEntry>();
        private static readonly Dictionary<string, double[]> SinceStart = new Dictionary<string, double[]>();   // root -> { high, low } of the trades since the start
        private static volatile int managedCount;
        public const double MoveGapMs = 500, MoveConfirmMs = 5000;
        public static Func<double> StrategyClock;     // test hook: the clock for the move rules (unused in NinjaTrader)
        public static Action FillGapForHarness;       // test hook: called between a fill's execution read and StratLock (unused in NinjaTrader)
        public static bool StrategyInline;            // test hook: moves and managed.txt writes on the calling thread (unused in NinjaTrader)

        private static double SNow() { Func<double> c = StrategyClock; return c != null ? c() : ChartBridgeTime.NowUtcMs(); }

        private static MEntry ManagedOf(string tag) { lock (StratLock) { MEntry m; return tag != null && ManagedByTag.TryGetValue(tag, out m) ? m : null; } }

        private static string TagOf(string name) { Match m = TagRx.Match(name ?? ""); return m.Success ? m.Groups[1].Value : null; }

        // Placement (PlaceOrderLocked, Sync held): the record, waiting for the fill. Fix1 (F5): managed.txt is written and the page
        // told by SaveNewManaged, after Sync and before the entry is sent.
        private static void NewManaged(string tag, Order entry, Account account, Instrument inst, bool buy, string root, StratParams s)
        {
            MEntry m = new MEntry { Tag = tag, Entry = entry, Account = account, Instrument = inst, Buy = buy, Root = root, S = s, NameStop = s.Stop };
            lock (StratLock) { ManagedByTag[tag] = m; managedCount = ManagedByTag.Count; saveDirty = true; }
        }

        // Fix1 (F5): a new strategy entry, before anything else about it is checked: refused for the whole run when managed.txt
        // could not be read at the start (its lines may be lost on the next write, and a fill would have no record), and until
        // it has been read (the first moments after a start). Null, or the plain reason.
        private static string StrategiesRunRefusal()
        {
            if (!PlansLoaded()) return "Order Strategies wait for managed.txt to be read (the first moments after a start); try again in a moment";
            bool failed;
            lock (StratLock) failed = managedReadFailed;
            return failed ? "Order Strategies are off for this run: managed.txt could not be read; fix the file and restart" : null;
        }

        // Fix1 (F5): PlaceOrderLocked (PlaceLock held, Sync not), before the entry is sent: its managed.txt line is written now,
        // whole through the temp file, so the entry is accepted only once its record would survive a restart. A write that
        // fails (after its few tries) refuses the entry: the record and the order's registration are undone, nothing is sent.
        private static string SaveNewManaged(string tag, Order order)
        {
            MEntry m = ManagedOf(tag);
            if (m == null) return "ChartBridge lost the strategy record before it was saved; nothing was sent";
            string err = WriteManaged();
            if (err != null)
            {
                lock (Sync) { Ours.Remove(order); BracketOfEntry.Remove(order); CidOf.Remove(order); DropId(order); }
                lock (StratLock) { ManagedByTag.Remove(tag); managedCount = ManagedByTag.Count; saveDirty = true; }
                ChartBridgeServer.Log("strategy entry CB#" + tag + " not sent: managed.txt could not be saved (" + err + ")");
                return "Order Strategy entry not sent: managed.txt could not be saved (" + err + "), so its strategy would not survive a restart; check ChartBridge's folder and try again";
            }
            // The page hears of it from a pool thread (PlaceLock is held here).
            if (StrategyInline) ManagedChanged(m, false);
            else ThreadPool.QueueUserWorkItem(delegate { try { ManagedChanged(m, false); } catch (Exception ex) { ChartBridgeServer.Log("managed error: " + ex.Message); } });
            return null;
        }

        // For Merge (lane B4): breakeven and trailing paused on an account and contract while a swap runs, and resumed after.
        internal static void PauseStrategies(Account account, Instrument inst, bool paused)
        {
            lock (StratLock)
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.Account == account && SameInstrument(m.Instrument, inst)) m.Paused = paused;
        }

        // For Merge (lane B4, integration): the target shares of a strategy entry, { t1Share, t2Share, t3Share } (0 for none),
        // from this file's own state: the live record, or the managed.txt line read at the start and not yet recovered. Null
        // when they are not known or cannot be read (Merge then refuses: never guessed).
        internal static int[] StrategyShares(string tag)
        {
            StratParams s = null;
            string json = null;
            lock (StratLock)
            {
                MEntry m;
                ManagedLine line;
                if (tag != null && ManagedByTag.TryGetValue(tag, out m) && m.S != null) s = m.S;
                else if (tag != null && ManagedLines.TryGetValue(tag, out line)) json = line.Json;
            }
            if (s == null && json != null && json.Length >= 2 && ParseStrategy(json.Substring(1, json.Length - 2), out s) != null) s = null;
            if (s == null || s.Counts != null) return null;   // 0.7.0: an agent's targets by count have no shares: Merge refuses, never a guess
            int[] shares = new int[3];
            for (int k = 0; k < s.T.Length && k < 3; k++) shares[k] = s.Share[k];
            return shares;
        }

        // For Merge (lane B4, integration; lead's default): after a swap that changed the brackets of an account and contract
        // (merged, restored or failed), breakeven and trailing stop for every managed entry there: the pairs they followed are
        // gone (cancelled, or placed again as new orders), and PROTOCOL "Merge" gives a merged stop no breakeven or trailing.
        // Every stop stays where it is, and the pages are told (managed, state unmanaged, with the reason).
        // Fix1 (F4): "no breakeven or trailing after a merge" is saved, not only kept in memory: each entry is marked merged and
        // managed.txt is written whole (through its temp file) here, on the merge's own thread, before the swap's line leaves
        // merge_swap.txt; a restart then recovers it as unmanaged ("merged"), and nothing moves its stop again.
        internal static void StrategiesMerged(Account account, Instrument inst, string text)
        {
            List<MEntry> hit = new List<MEntry>();
            lock (StratLock)
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.Account == account && SameInstrument(m.Instrument, inst) && m.State != "done")
                    {
                        m.NoMoves = true; m.Paused = false; m.Merged = true;
                        if (m.State != "waiting") { m.State = "unmanaged"; m.Text = text; m.Quiet = false; }
                        hit.Add(m);
                    }
            if (hit.Count > 0)
            {
                lock (StratLock) saveDirty = true;
                WriteManagedLogged();   // durable now (a failed write is loud and tried again every 2 s, as every managed.txt write)
            }
            foreach (MEntry m in hit) ManagedChanged(m, false);
        }

        // Integration: the one v3 handshake (ChartBridgeV3.TellLanes) for a page that signed in before its client message.
        internal static void SendManagedAfterClient(ChartBridgeClient client) { SendManagedTo(client); }

        // 0.7.0: the agent channel's flatten (the flat time, its own flatten, the time stop) stops the moves of its managed entries there
        // before it cancels their legs, as a page Flatten does.
        internal static void AgentStopManaging(Account account, Instrument inst) { if (account != null && inst != null) StopManaging(account, inst); }
        internal static bool AgentStrategiesOn { get { return StrategiesOn; } }

        // Flatten on an account and contract: breakeven and trailing stop there (its cancels would otherwise race a move).
        private static void StopManaging(Account account, Instrument inst)
        {
            lock (StratLock)
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.Account == account && SameInstrument(m.Instrument, inst)) m.NoMoves = true;
        }

        // ---------------------------------------------------------- per fill increment: one pair per target bucket
        // Called first by PlaceLegs (the v2 path: from an order event, the full increment; from the scan, what the settled
        // position holds). True when the entry is an Order Strategy entry (handled here).
        private static bool PlaceStrategyLegs(Bracket br, int filled, int qty, double incPrice, string where)
        {
            MEntry m = ManagedOf(br.Tag) ?? ReviveDone(br.Tag, where);   // fix1: the 2 s check may have just called it done (a race)
            if (m == null) return false;
            StratParams s = m.S;
            if (s == null && m.NameStop > 0)
            {
                // Fix1 (F5): its parameters were lost in a restart, and the entry's own name carries the stop ticks: the protective
                // stop (a stop-market, the strategy's distance from this increment's fill), no target, never moved. Said loudly.
                s = new StratParams { Name = "stop from the order name", Stop = m.NameStop, StopLimit = -1 };
                Alarm(where + ": Order Strategy entry CB#" + br.Tag + " filled " + qty + " and its strategy could not be read after the restart (" + (m.Text ?? "managed.txt") +
                      "); ChartBridge placed its protective stop from the order's name, " + m.NameStop + " ticks from the fill; NO TARGET, no breakeven or trailing; manage it by hand");
            }
            if (s == null)
            {
                // Its parameters were lost in a restart: never legs from a guess. Watched by the missing-stop alarm.
                lock (Sync) { br.CoveredNoStop += qty; Manage(br.Account, br.Instrument); }
                lock (StratLock) m.Quiet = false;
                Alarm(where + ": NO STOP: " + qty + " contract(s) of Order Strategy entry CB#" + br.Tag + " filled, and its strategy could not be read after the restart (" +
                      (m.Text ?? "managed.txt") + "), so no stop or target was placed (never a guess); set the stop in NinjaTrader");
                ManagedChanged(m, false);
                return true;
            }
            double tick = br.Instrument.MasterInstrument.TickSize;
            string px = incPrice.ToString("0.########", CultureInfo.InvariantCulture);
            double fill = double.Parse(px, CultureInfo.InvariantCulture);   // the price as the leg names carry it (what a restart reads)
            OrderAction exit = br.EntryIsBuy ? OrderAction.Sell : OrderAction.Buy;
            int[] counts = s.T.Length == 0 ? new[] { qty } : s.Counts != null ? AllocateInOrder(qty, s.Counts, s.Buckets, br.Account, br.Tag) : Allocate(qty, s.Share);
            // 0.7.0, the live pieces 4: the first target at the nearest level, picked at this fill from the levels the engine knows now
            double firstAt = double.NaN;
            if (!double.IsNaN(s.FirstMinR))
            {
                List<double> known = null;
                double etNow = FillEtOf(ChartBridgeServer.RootFor(br.Instrument));   // the review, N1: the market's clock, not the PC's
                string kr = ChartBridgeServer.RootFor(br.Instrument);
                bool priorOnly = s.FirstSession != null && s.FirstSession.Length == 0;   // 0.9.2: no session level named
                if (priorOnly) known = new List<double>(s.FirstPrior);
                else lock (StratLock) { EngBars eb; if (kr != null && EngByRoot.TryGetValue(kr, out eb) && eb.Profile.Proven && !double.IsNaN(etNow)) known = eb.Profile.Known(etNow, s.FirstPrior, tick, s.FirstSession); }
                double risk = RiskOf(s, incPrice, br.EntryIsBuy, tick);
                firstAt = PickFirst(incPrice, br.EntryIsBuy, risk, known ?? new List<double>(s.FirstPrior), s.FirstMinR, s.FirstCapR, tick);
                if (known == null)
                    Alarm(where + ": Order Strategy entry CB#" + br.Tag + ": the session's own levels (" + (s.FirstSession != null ? string.Join(", ", s.FirstSession) : "VWAP, the developing POC, the overnight and the initial balance") + ") are not ChartBridge's own now (a feed drop or a restart since the session opened), so its " + (s.FirstBe ? "first " : "") + "target was picked from the prior day's levels alone: " + CbJson.Num(firstAt));
            }
            // 0.9.2: the middle band target and the EMA trail's first stop, from the bars of their size ended by this fill's trade
            double bandAt = double.NaN, emaStop = double.NaN;
            if (s.Band > 0 || s.EmaTrail > 0)
            {
                string kr = ChartBridgeServer.RootFor(br.Instrument);
                double etNow = FillEtOf(kr);
                int mins = s.Band > 0 ? s.Band : s.EmaTrail;
                List<double> cl = null;
                lock (StratLock)
                {
                    EngBars eb;
                    if (kr != null && !double.IsNaN(etNow) && EngByRoot.TryGetValue(kr, out eb) && (mins == 5 ? eb.Atr5 : eb.Atr1).Proven)
                        cl = (mins == 5 ? eb.Atr5 : eb.Atr1).ClosesEndedBy((long)Math.Round(etNow * 1000));
                }
                string lost = cl == null ? "the session's own " + mins + " minute bars are not ChartBridge's own now (a feed drop or a restart since the session opened)" : null;
                if (s.Band > 0)
                {
                    double mid = cl == null ? double.NaN : EngAtr.MidOf(cl, BandLength);
                    bandAt = BandTarget(incPrice, br.EntryIsBuy, mid, tick);
                    if (double.IsNaN(bandAt) && !m.BandSaid)
                    {
                        m.BandSaid = true;
                        ChartBridgeServer.Log(where + ": Order Strategy entry CB#" + br.Tag + " filled at " + CbJson.Num(incPrice) + " with no target: " + (lost ?? (double.IsNaN(mid) ? "the middle band of its " + mins + " minute bars is not known yet (fewer than " + BandLength + " bars this session)" :
                                              "the middle band of its " + mins + " minute bars, " + CbJson.Num(Math.Floor(mid / tick + 0.5) * tick) + ", is not a tick beyond the fill")) + "; it keeps its stop and goes out by it or at the flat");
                    }
                }
                else
                {
                    double ema = cl == null ? double.NaN : EngAtr.EmaOf(cl, cl.Count, s.EmaLen);
                    emaStop = EmaFirstStop(incPrice, br.EntryIsBuy, ema, tick);
                    if (lost != null) Alarm(where + ": Order Strategy entry CB#" + br.Tag + ": " + lost + ", so its EMA trail's first stop is " + EmaTrailMinTicks + " ticks from the fill: " + CbJson.Num(emaStop));
                }
            }
            // Every bucket's stop is the same level: from this increment's own fill (v2's ATM rule), a stop-limit's limit beyond it.
            double sp = !double.IsNaN(emaStop) ? emaStop : StopLevel(s, incPrice, br.EntryIsBuy, tick);   // 0.7.0: at its own price when the plan names one; 0.9.2: the EMA trail's own
            double lp = s.StopLimit >= 0 ? Round(br.EntryIsBuy ? sp - s.StopLimit * tick : sp + s.StopLimit * tick, tick) : 0;
            string root = ChartBridgeServer.RootFor(br.Instrument);
            double last = 0, now = ChartBridgeTime.NowUtcMs();
            // v2's stop-already-traded rule, per pair: a trade from the last 2 seconds at or through the stop level proves it;
            // a market exit then, never a stop through the market.
            bool lastFresh = root != null && FreshLast(root, FreshTickMs, out last);
            bool through = lastFresh && (br.EntryIsBuy ? sp >= last : sp <= last);
            // 0.7.0: a stop at a price the fill already passed (the fill slipped through it): the backtest's stop goes out on the next
            // trade, so the pair goes out at market now, as a stop already traded does
            if (!double.IsNaN(s.StopAt) && (br.EntryIsBuy ? sp >= incPrice - 1e-9 : sp <= incPrice + 1e-9)) through = true;
            // 0.7.0 (the review, N1 and c): the fill's time from the execution (else the last trade's), and the ATR trail's best from
            // the trades at or after it (the engine's: from the fill's own trade), else the last trade
            double fillEtNow = FillEtOf(root), trailBest0 = lastFresh && last > 0 ? last : fill;
            lock (StratLock)
            {
                EngBars eb0;
                if (root != null && !double.IsNaN(fillEtNow) && EngByRoot.TryGetValue(root, out eb0)) { double b0 = eb0.BestSince(fillEtNow, br.EntryIsBuy); if (!double.IsNaN(b0)) trailBest0 = b0; }
            }
            List<Order> send = new List<Order>();
            List<MPair> made = new List<MPair>();
            List<string> placed = new List<string>();
            int exited = 0;
            for (int i = 0; i < counts.Length; i++)
            {
                int c = counts[i], k = i + 1;
                if (c <= 0) continue;   // a target that gets 0 is dropped for this increment
                string mark = " f" + filled.ToString(CultureInfo.InvariantCulture) + " q" + c.ToString(CultureInfo.InvariantCulture) +
                              " p" + px + " k" + k.ToString(CultureInfo.InvariantCulture);
                if (through)
                {
                    Order x = br.Account.CreateOrder(br.Instrument, exit, OrderType.Market, OrderEntry.Manual, TimeInForce.Day, c, 0, 0, "",
                        "CB#" + br.Tag + " exit" + mark, NinjaTrader.Core.Globals.MaxDate, null);
                    lock (Sync) { IdFor(x); Ours.Add(x); Manage(br.Account, br.Instrument); }
                    send.Add(x);
                    exited += c;
                    continue;
                }
                bool hasTarget = i < s.T.Length && !(i == 0 && s.Band > 0 && double.IsNaN(bandAt));   // 0.7.0: a split's bare rest (restBare) has a stop only; 0.9.2: so has a middle band not a tick beyond the fill
                double tp = !hasTarget ? 0 : i == 0 && !double.IsNaN(firstAt) ? firstAt : i == 0 && s.Band > 0 ? bandAt : TargetLevel(s, i, incPrice, br.EntryIsBuy, tick);   // 0.7.0: in R from the stop's price when given; the nearest level; 0.9.2: the middle band
                string oco = hasTarget ? "cb-" + br.Tag + "-f" + filled.ToString(CultureInfo.InvariantCulture) + "-" + k.ToString(CultureInfo.InvariantCulture) : "";
                Pair pair = new Pair { Bracket = br, Qty = c };
                pair.Stop = br.Account.CreateOrder(br.Instrument, exit, s.StopLimit >= 0 ? OrderType.StopLimit : OrderType.StopMarket, OrderEntry.Manual, TimeInForce.Gtc, c,
                    s.StopLimit >= 0 ? lp : 0, sp, oco, "CB#" + br.Tag + " stop" + mark, NinjaTrader.Core.Globals.MaxDate, null);
                if (hasTarget)
                    pair.Target = br.Account.CreateOrder(br.Instrument, exit, OrderType.Limit, OrderEntry.Manual, TimeInForce.Gtc, c, tp, 0, oco,
                        "CB#" + br.Tag + " target" + mark, NinjaTrader.Core.Globals.MaxDate, null);
                lock (Sync)
                {
                    Manage(br.Account, br.Instrument);
                    foreach (Order leg in new[] { pair.Stop, pair.Target })
                        if (leg != null) { IdFor(leg); PairOfLeg[leg] = pair; LegBorn[leg] = now; Ours.Add(leg); send.Add(leg); }
                }
                made.Add(new MPair { K = k, F = filled, Qty = c, Fill = fill, Best = s.AtrTrail > 0 ? trailBest0 : fill, Stop = pair.Stop, Target = pair.Target, FillEt = fillEtNow, TrailBest = trailBest0 });   // an ATR trail's best (saved in managed.txt) is its trail's: a restart reads it back
                placed.Add("k" + k + " " + c + (hasTarget ? " target " + CbJson.Num(tp) : ""));
            }
            bool revived;
            double fillEt = EtNowSeconds();
            long execSession = m.Session == 0 ? FillSession(m.Entry) : 0;   // 1.42: read before StratLock (the account's own lock)
            Action gap = FillGapForHarness;
            if (gap != null) gap();
            bool guessed, guessedNow = false;
            lock (StratLock)
            {
                if (m.Session == 0)
                {
                    // review HIGH 1: the session it first filled in, saved in managed.txt. 1.42: from NinjaTrader's own time of its first
                    // execution (an entry filled at 18:00:00.2 whose execution comes before the session's first trade is in the new
                    // session; before 1.42 it got the earlier of the clock's and the latest trade's, the session before, and its bar
                    // trail was ended at once). With no execution listed yet: the earlier of the clock's and the latest trade's seen on
                    // root as before (the earlier ends the bar trail sooner, never later), taken again from the execution when it comes
                    // (StrategyExecution); 0 when none is known (then ended at the next session's first trade, or at a restart)
                    if (execSession > 0) m.Session = execSession;
                    else
                    {
                        long seen, clock = double.IsNaN(fillEt) ? 0 : SessionDay(fillEt);
                        if (root != null && RootSession.TryGetValue(root, out seen) && (clock == 0 || seen < clock)) clock = seen;
                        m.Session = clock;
                        m.SessionGuessed = true;
                        guessedNow = true;
                    }
                    saveDirty = true;
                }
                m.Pairs.AddRange(made);
                // 0.9.2 (the review): an ATR or EMA trail whose fill's own bar finished before this fill came here (the trade that
                // finishes it can come before the execution) never saw that bar's completion: its trail step for that bar runs now,
                // once, by the same rule (TrailDue: only the trade's way, strictly on the stop's side of that bar's close); the move is
                // sent at the next trade by MoveDue's rules (500 ms apart, never at or through the last trade). The ATR trail's best is
                // the trades from the fill to that bar's end, as at the bar's completion.
                EngBars ebT;
                if ((s.AtrTrail > 0 || s.EmaTrail > 0) && !m.NoMoves && root != null && EngByRoot.TryGetValue(root, out ebT))
                {
                    EngAtr a = TrailMinutes(s) == 5 ? ebT.Atr5 : ebT.Atr1;
                    if (a.Proven && a.DoneEnd > 0)
                        foreach (MPair p in made)
                        {
                            if (p.Stop == null || !(a.DoneEnd > p.FillEt * 1000)) continue;
                            double keep = p.TrailBest;
                            if (s.AtrTrail > 0) { double b = ebT.BestBetween(p.FillEt, a.DoneEnd / 1000.0, m.Buy); p.TrailBest = double.IsNaN(b) ? p.Fill : b; }
                            TrailDue(m, p, last, null, a);
                            p.TrailBest = keep;
                        }
                }
                // 1.42: its execution is of a session before a trade already seen on root (its fill handled after the open): that
                // session's close has passed, so its bar trail ends now (the open's trade ended the others before this fill came).
                // So does a guessed session before the latest trade's (the PC clock behind the feed): its execution may never come,
                // and every fallback ends the trail sooner, never later (a guess equal to the latest trade's session trails on)
                if ((execSession > 0 && m.Session == execSession) || guessedNow) SessionPassedLocked(m, m.Session);
                m.Quiet = false;
                if (m.State == "waiting") m.State = m.NoMoves ? "unmanaged" : "active";
                revived = ReviveLocked(m);   // fix1: called done between the lookup and here: back, with these pairs
                guessed = m.SessionGuessed;
            }
            // 1.42 review LOW 2: an execution delivered between FillSession above and StratLock found no guessed entry
            // (StrategyExecution) and was let go: read the list again, and take it as StrategyExecution does (ExecSessionLocked)
            if (guessed)
            {
                long listed = FillSession(m.Entry);   // outside StratLock (the account's own lock)
                if (listed > 0) lock (StratLock) ExecSessionLocked(m, listed);
            }
            if (revived) ChartBridgeServer.Log("strategy entry CB#" + m.Tag + " on " + where + ": its record was called done as this fill came; kept with its new legs");
            br.Account.Submit(send.ToArray());
            // 0.4.0 copier (integration): the leader's fill increment, once, with its full quantity and the stop that lives longest
            // (the last bucket's: the earlier buckets' stops go with their targets); every bucket's stop is at the same level and
            // breakeven and trailing move them together, so the followers' stops follow it. Exited at once: null, not copied.
            Order copierStop = exited > 0 || made.Count == 0 ? null : made[made.Count - 1].Stop;
            CopierLeaderFill(br, filled, qty, incPrice, copierStop, sp);
            if (exited > 0) Alarm(where + ": price had already passed the stop level " + CbJson.Num(sp) + " (last " + CbJson.Num(last) + "); exited " + exited + " at market");
            else ChartBridgeServer.Log("strategy \"" + s.Name + "\" legs placed for " + qty + " on " + where + ": stop " + CbJson.Num(sp) + (s.StopLimit >= 0 ? " (limit " + CbJson.Num(lp) + ")" : "") + "; " + string.Join(", ", placed));
            ManagedChanged(m, true);
            return true;
        }

        // ---------------------------------------------------------- breakeven and trailing
        // NoteLast (NinjaTrader's market data thread), for every trade while strategies is on. Cheap: the high and low since
        // the start, and with no managed entry nothing else. A move that is due is sent off this thread.
        // et: the trade's time in New York wall seconds (the chart's convention, ChartBridgeTime.EtSeconds), NaN when not known (the
        // bar trail then takes nothing from it).
        // 0.7.0 (the live pieces 4): every live trade, with its volume (the engine's own VWAP and developing POC read it), as NoteLast.
        public static void NoteLast(string root, double price, double et, long vol)
        {
            lock (Last) Last[root] = new double[] { price, ChartBridgeTime.NowUtcMs() };
            if (StrategiesOn) StrategyTrade(root, price, et, vol);
        }

        private static void StrategyTrade(string root, double price, double et) { StrategyTrade(root, price, et, 0); }
        private static void StrategyTrade(string root, double price, double et, long vol)
        {
            if (root == null || !(price > 0)) return;
            List<long[]> rtFin = null;            // 0.7.0: the engine's Range bars this trade finished
            EngFill engAsk = null;                // 0.7.0: the backfill to ask NinjaTrader for (off StratLock, after it)
            bool engTell = false;                 // 0.7.0 (the review, S3): the root's held bars changed: every agent a new welcome
            List<string> lostSay = null;          // 0.7.0 (the review, N3): entries whose trail's bars were lost (one Warn each)
            EngAtr atrDone1 = null, atrDone5 = null;   // 0.7.0: the engine's ATR bars this trade completed
            EngBars eng = null;
            List<KeyValuePair<MPair, double>> due = null;
            List<MEntry> touched = null, barTell = null;
            double now = SNow();
            bool ended = false;
            try {   // the body is not indented one more step, so the lines below stay as they were
            lock (StratLock)
            {
                double[] hl;
                if (!SinceStart.TryGetValue(root, out hl)) SinceStart[root] = new double[] { price, price };
                else { if (price > hl[0]) hl[0] = price; if (price < hl[1]) hl[1] = price; }
                List<TrailBars> closed = null;
                if (!double.IsNaN(et) && et > 0)
                {
                    // the session (Anthony 2026-11-01: every trade closes by the end of the day): the first trade of a later session
                    // than the last one seen on root starts every kind over and ends the bar trail of every entry filled before it.
                    // Review HIGH 1: the first trade seen this run (after a start or a restart) ends it too for every entry filled in an
                    // earlier session (its saved session), as ChartBridge may not have been running at that session's close.
                    long d = SessionDay(et), was;
                    bool had = RootSession.TryGetValue(root, out was), open = had && d > was;
                    if (!had || d > was) RootSession[root] = d;
                    double lastEt;
                    if (!RootLastEt.TryGetValue(root, out lastEt) || et > lastEt) RootLastEt[root] = et;
                    // Review HIGH 2: a feed drop marks a gap on root. A trade of the same session well after the drop (the feed was back
                    // before the close) clears it; the next session's first trade while it is still marked was not seen from the open.
                    double gapSince;
                    bool gap = BarGapSince.TryGetValue(root, out gapSince);
                    if (gap && had && d == was && et > gapSince + BarGapClearSec) { BarGapSince.Remove(root); gap = false; }
                    if (open || !had) { if (EndBarTrailsLocked(root, d)) ended = true; }
                    EnsureBars(root);
                    // 0.7.0, the live pieces 4: the engine's own bars and levels, from every trade (a late trade of an earlier session builds
                    // nothing; a session open with the feed known down, or the first trade of this run, never makes them the session's own)
                    // 0.7.1 (a trading PC, 2026-12-04, ZB): only for the agent channel's roots (EngRoot: NQ, MNQ, ES, MES, a 0.25 tick); any
                    // other root builds none, so it never asks NinjaTrader for its session's history, warns or raises the alarm
                    // (the review of 1aba5f6: the answer kept per root, read again only at the root's first trade or a session's open)
                    bool engRoot;
                    if (open || !had || !EngRootIs.TryGetValue(root, out engRoot)) { engRoot = EngRoot(root); EngRootIs[root] = engRoot; }
                    eng = engRoot ? EngOf(root) : null;
                    if (eng != null && !(had && d < was))
                    {
                        if (open) { if (gap) eng.Reset(); else eng.SessionOpen(d); }
                        // 0.7.0 (the review, S3): the run's first trade is this session's open when ChartBridge started before the
                        // session's 18:00, saw no feed drop since and the trade is within EngOpenSec of 18:00 (the open's first trades)
                        else if (!had && !gap && !FeedDroppedThisRun && et - (d * 86400.0 - 21600) <= EngOpenSec && RunStartEt() < d * 86400.0 - 21600) eng.SessionOpen(d);
                        bool d1, d5;
                        rtFin = eng.Trade(d, et, price, vol, out d1, out d5);
                        if (d1) atrDone1 = eng.Atr1;
                        if (d5) atrDone5 = eng.Atr5;
                        if (!eng.Atr1.Proven || !eng.Atr5.Proven || !eng.Profile.Proven) engAsk = EngGapLocked(root, d, et, price, vol, now);   // 0.7.0: the backfill
                        // 0.7.0 (the review, S3): a new welcome whenever the root's rangeBars or sessionBars changes
                        bool[] told; bool rb = eng.Range40.Proven, sb = eng.Atr1.Proven && eng.Atr5.Proven && eng.Profile.Proven;
                        if (!EngTold.TryGetValue(root, out told) || told[0] != rb || told[1] != sb) { EngTold[root] = new[] { rb, sb }; engTell = true; }
                    }
                    List<TrailBars> list;
                    if (!(had && d < was) && BarsByRoot.TryGetValue(root, out list))   // a late trade of an earlier session builds nothing
                    {
                        if (open)
                        {
                            // the feed was down across the open (or ChartBridge cannot tell): every kind starts over as after a drop, so the
                            // first minute bar is partial and range bars are not proven, never whole or proven from this session's open
                            if (gap) { foreach (TrailBars tb in list) tb.Reset(); BarGapSince.Remove(root); }
                            else foreach (TrailBars tb in list) tb.SessionOpen(d);
                        }
                        foreach (TrailBars tb in list) if (tb.Trade(et, price)) { if (closed == null) closed = new List<TrailBars>(); closed.Add(tb); }
                    }
                }
                if (managedCount == 0) return;
                if (closed != null) foreach (TrailBars tb in closed) BarClosed(root, tb);
                foreach (MEntry m in ManagedByTag.Values)
                {
                    if (m.Root == root && m.S != null && m.S.BarTrail > 0 && BarStateChangedLocked(m)) { if (barTell == null) barTell = new List<MEntry>(); barTell.Add(m); }   // said plainly on the chart
                    if (m.Root != root || m.S == null || m.Pairs.Count == 0) continue;
                    bool moved = false;
                    foreach (MPair p in m.Pairs)
                    {
                        if (!m.NoMoves && EngTrail(m.S)) TrailDue(m, p, price, rtFin, TrailMinutes(m.S) == 5 ? atrDone5 : atrDone1);   // 0.7.0, pieces 4: before this trade's best (0.9.2: the EMA trail too)
                        if (eng != null && !m.NoMoves && EngTrail(m.S))
                        {
                            bool held = m.S.RangeTrail > 0 ? eng.Range40.Proven : (TrailMinutes(m.S) == 5 ? eng.Atr5 : eng.Atr1).Proven;
                            if (!held && !m.TrailLostSaid)
                            {
                                m.TrailLostSaid = true;
                                if (lostSay == null) lostSay = new List<string>();
                                lostSay.Add("Order Strategy entry CB#" + m.Tag + ": the bars its " + (m.S.RangeTrail > 0 ? "Range 40" : m.S.EmaTrail > 0 ? "EMA" : "ATR") + " trail reads are lost (a start or a feed drop part way into the session): its stop stays where it is until they are rebuilt from NinjaTrader's history and checked");
                            }
                            else if (held) m.TrailLostSaid = false;
                        }
                        if (m.Buy ? price > p.Best : price < p.Best) { p.Best = price; moved = true; }
                        // the ATR trail's best: not while the root's session bars are not ChartBridge's own (the backfill replays those
                        // trades in order once they are, EngReplayTrade)
                        if ((eng == null || (eng.Atr1.Proven && eng.Atr5.Proven)) && (p.TrailBest == 0 || (m.Buy ? price > p.TrailBest : price < p.TrailBest))) p.TrailBest = price;
                        if (m.NoMoves || m.Paused || !Enabled || !StrategiesOn) continue;
                        double level;
                        if (MoveDue(m, p, price, now, out level))
                        {
                            // 0.7.0 (the review, S1): the trail's level stays in TrailWant when the move is handed off, so a move let go
                            // (rejected, a disconnect, the position not open, unconfirmed) is tried again at a later trade, not at the next
                            // bar; MoveDue skips it once the stop is there, and TrailDue replaces it only with a tighter one
                            p.Pending = level; p.PendingAt = now; p.LastMoveMs = now;
                            if (due == null) due = new List<KeyValuePair<MPair, double>>();
                            due.Add(new KeyValuePair<MPair, double>(p, level));
                        }
                    }
                    if (moved) { if (touched == null) touched = new List<MEntry>(); touched.Add(m); }
                }
            }
            } finally
            {
                if (ended) SaveManagedSoon(true);
                if (engAsk != null) EngAsk(engAsk);
                if (engTell) { try { ChartBridgeAgents.EngineBarsChanged(); } catch (Exception) { } }
                if (lostSay != null) foreach (string w in lostSay) Warn(w);
            }   // review HIGH 1: an ended bar trail is saved at once ("barEnded"), also on the early return
            if (touched != null) SaveManagedSoon(false);   // the best price: at most once a second
            if (barTell != null) foreach (MEntry m in barTell) ManagedChanged(m, false);   // the bar trail's state changed (building, on, not proven yet, ended)
            if (due == null) return;
            if (StrategyInline) SendMoves(due);
            else ThreadPool.QueueUserWorkItem(delegate { SendMoves(due); });
        }

        // ---------------------------------------------------------- 0.7.0, the live pieces 4: the engine's own bars and levels
        // Bot-Lab's engine (teststudio/engine.py) trails and picks from bars and levels it builds from the whole session's tape; the
        // spec runner's trails and nearest-level split follow it only where ChartBridge builds the very same ones (Anthony
        // 2026-12-03, "Exact, but keep 500 ms"). Per root, from every trade ChartBridge sees (NoteLast, New York wall time):
        //  - EngRange: Range bars exactly as botlab/rangebars.py build (Break at EOD; a bar finished at exactly the range, its drawn
        //    edges; phantom bars made and finished by the trade that jumps past them), each finished bar given with its drawn open,
        //    high, low and close at the trade that finishes it. Its own only from the sync point (TrailBars' rule: the session's
        //    first trade seen while running, or a swing of more than the range each way, docs/RANGE_BARS.md RangeSync);
        //  - EngAtr: the session's 1 or 5 minute bars as teststudio/germanicus.py bars (a bar per clock span holding trades,
        //    start-inclusive: a trade at exactly 10:05:00.000 opens the 10:05 bar) and NinjaTrader's ATR(14), Wilder, from the
        //    session's first bar (teststudio/barindicators.py _atr_series). Its own only when ChartBridge saw the session's first
        //    trade and every trade since (no feed drop, no restart): an ATR cannot be resynced;
        //  - EngProfile: the session VWAP (every trade from the session's first), the developing POC (regular hours trades with
        //    volume, botlab/levels.py developing_poc: whole-tick rows, the most volume, of a tie the row nearest the middle of the
        //    profile, of two the lower), the overnight high and low (before 09:30) and the initial balance (09:30 to 10:29:59.999),
        //    as botlab/levels.py; its own under the ATR's condition.
        internal sealed class EngRange
        {
            public readonly long R;
            private bool have, synced, curOwn;
            private long day, op0, hi, lo, cl, syncDay = long.MinValue, sMin, sMax, sPeak, sTrough;
            public EngRange(int r) { R = r; }
            public EngRange Clone() { return (EngRange)MemberwiseClone(); }   // value fields only
            public bool Proven { get { return synced; } }
            public void Reset() { have = false; synced = false; curOwn = false; syncDay = long.MinValue; }
            public void SessionOpen(long d) { have = false; synced = true; syncDay = d; }
            // One trade (d its session, P its price in whole ticks): the bars it finished that are the engine's own, {open, high, low,
            // close} in ticks, oldest first; null when none.
            public List<long[]> Trade(long d, long P)
            {
                Sync(d, P);
                List<long[]> fin = null;
                if (!have || d != day)
                {
                    if (have && curOwn) fin = new List<long[]> { new[] { op0, hi, lo, cl } };   // the session's last bar ends at the new session
                    have = true; day = d; op0 = hi = lo = cl = P; curOwn = synced;
                    return fin;
                }
                bool up;
                if (P > lo + R) up = true;
                else if (P < hi - R) up = false;
                else { if (P > hi) hi = P; if (P < lo) lo = P; cl = P; return null; }
                long edge = up ? lo + R : hi - R;
                if (up ? edge > cl : edge < cl) { if (up) hi = edge; else lo = edge; cl = edge; }
                if (curOwn) fin = new List<long[]> { new[] { op0, hi, lo, cl } };
                long op = up ? edge + 1 : edge - 1;
                while (up ? P > edge : P < edge)
                {
                    edge = up ? Math.Min(P, op + R) : Math.Max(P, op - R);
                    long h = up ? edge : op, l = up ? op : edge;
                    if (edge != P) { if (synced) { if (fin == null) fin = new List<long[]>(); fin.Add(new[] { op, h, l, edge }); } }   // a phantom bar
                    else { op0 = op; hi = h; lo = l; cl = edge; curOwn = synced; }
                    op = up ? edge + 1 : edge - 1;
                }
                return fin;
            }
            private void Sync(long d, long P)
            {
                if (synced) return;
                if (syncDay == long.MinValue) { syncDay = d; sMin = sMax = sPeak = sTrough = P; return; }
                if (d != syncDay) { syncDay = d; synced = true; return; }
                if ((sPeak - sMin > R && P < sPeak - R) || (sMax - sTrough > R && P > sTrough + R)) { synced = true; return; }
                if (P < sMin) { sMin = P; sPeak = P; } else if (P > sPeak) sPeak = P;
                if (P > sMax) { sMax = P; sTrough = P; } else if (P < sTrough) sTrough = P;
            }
        }

        internal sealed class EngAtr
        {
            public const int Length = 14;
            public readonly long Span;
            private bool own, have;
            private long day, k;
            private double o, h, l, c, prevC, sum, atr;
            private int n;
            // 0.9.2: each completed bar's close and end stamp (New York wall ms), the session's own, oldest first: the EMA trail's EMA
            // and the middle band are worked out from them (chart-engine's emaAt and bandsAt on the session's bars from 18:00)
            private List<double> closes = new List<double>();
            private List<long> ends = new List<long>();
            public EngAtr(int minutes) { Span = minutes * 60000L; }
            public EngAtr Clone() { EngAtr x = (EngAtr)MemberwiseClone(); x.closes = new List<double>(closes); x.ends = new List<long>(ends); return x; }   // its own lists (0.9.2)
            public bool Proven { get { return own; } }
            public void Reset() { own = false; have = false; n = 0; closes = new List<double>(); ends = new List<long>(); }
            public void SessionOpen(long d) { own = true; have = false; n = 0; day = d; closes = new List<double>(); ends = new List<long>(); }
            // One trade (ms: New York wall ms): true when it is the first trade of a later bar, so the bar before is complete; its
            // ATR (NaN before the 14th bar) and close are then DoneAtr and DoneClose, its end stamp DoneEnd.
            public double DoneAtr, DoneClose;
            public long DoneEnd;
            public bool Trade(long d, long ms, double price)
            {
                long kk = (long)Math.Floor((double)ms / Span);
                if (have && d != day) have = false;   // a later session without SessionOpen: never this one's own (own stays as set)
                if (!have) { have = true; day = d; k = kk; o = h = l = c = price; return false; }
                if (kk == k) { if (price > h) h = price; if (price < l) l = price; c = price; return false; }
                if (kk < k) return false;
                double pc = n > 0 ? prevC : c;
                double tr = Math.Max(h - l, Math.Max(Math.Abs(h - pc), Math.Abs(l - pc)));
                if (n < Length) { sum += tr; if (n == Length - 1) atr = sum / Length; }
                else atr = ((Length - 1) * atr + tr) / Length;
                if (n == 0) sum = tr;
                n++;
                DoneAtr = n >= Length ? atr : double.NaN; DoneClose = c; DoneEnd = (k + 1) * Span;
                closes.Add(c); ends.Add(DoneEnd);   // 0.9.2
                prevC = c; k = kk; o = h = l = c = price;
                return true;
            }
            // 0.9.2: the EMA of len bars at the bar just completed (DoneEnd), NaN before its len-th bar (the EMA trail's move).
            public double DoneEma(int len) { return EmaOf(closes, closes.Count, len); }
            // 0.9.2: the closes of the bars ended by New York wall ms ms (a bar's end at or before it, teststudio/barindicators.py
            // _last_ended), oldest first: the completed ones, and the bar still forming here when its end is at or before ms (every
            // trade of it came before the trade at ms; the trade that completes it has not come yet). Never a bar ending after ms.
            public List<double> ClosesEndedBy(long ms)
            {
                int i = ends.Count;
                while (i > 0 && ends[i - 1] > ms) i--;
                List<double> got = closes.GetRange(0, i);
                if (have && i == ends.Count && (k + 1) * Span <= ms) got.Add(c);
                return got;
            }
            // chart-engine's emaAt at the last of count closes (teststudio/movinglevels.py _ema_series): seeded at the len-th close with
            // the simple average of the first len, then prev + (close - prev) x 2 / (len + 1); NaN before the len-th close.
            internal static double EmaOf(IList<double> cl, int count, int len)
            {
                if (len < 1 || count < len) return double.NaN;
                double s = 0;
                for (int j = 0; j < len; j++) s += cl[j];
                double e = s / len, a = 2.0 / (len + 1);
                for (int i = len; i < count; i++) e = e + (cl[i] - e) * a;
                return e;
            }
            // chart-engine's bandsAt middle at the last of the closes (teststudio/barindicators.py _bands_series): the simple average of
            // the last len, summed oldest first; NaN with fewer than len.
            internal static double MidOf(IList<double> cl, int len)
            {
                if (len < 1 || cl.Count < len) return double.NaN;
                double s = 0;
                for (int j = cl.Count - len; j < cl.Count; j++) s += cl[j];
                return s / len;
            }
        }

        internal sealed class EngProfile
        {
            public const long RthOpen = 34200, IbEnd = 37800, RthEnd = 57600;   // 09:30, 10:30, 16:00 New York (seconds of the day)
            private bool own;
            private double pv, v, onH = double.NaN, onL = double.NaN, ibH = double.NaN, ibL = double.NaN;
            private Dictionary<long, long> rows = new Dictionary<long, long>();
            private long rlo, rhi, maxv, poc = long.MinValue;
            private HashSet<long> tied = new HashSet<long>();
            public EngProfile Clone() { EngProfile c = (EngProfile)MemberwiseClone(); c.rows = new Dictionary<long, long>(rows); c.tied = new HashSet<long>(tied); return c; }
            public bool Proven { get { return own; } }
            public void Reset() { own = false; Clear(); }
            public void SessionOpen() { own = true; Clear(); }
            private void Clear() { pv = 0; v = 0; onH = onL = ibH = ibL = double.NaN; rows.Clear(); maxv = 0; poc = long.MinValue; tied.Clear(); }
            public void Trade(double et, double price, long vol, double tick)
            {
                long tod = ((long)Math.Floor(et)) % 86400;
                pv += price * vol; v += vol;
                if (tod >= 64800 || tod < RthOpen) { if (double.IsNaN(onH) || price > onH) onH = price; if (double.IsNaN(onL) || price < onL) onL = price; }
                else if (tod < IbEnd) { if (double.IsNaN(ibH) || price > ibH) ibH = price; if (double.IsNaN(ibL) || price < ibL) ibL = price; }
                if (vol <= 0 || tod < RthOpen || tod >= RthEnd) return;
                long r = (long)Math.Floor(price / tick + 0.5), x;
                rows.TryGetValue(r, out x); x += vol; rows[r] = x;
                bool dirty = false;
                if (poc == long.MinValue && rows.Count == 1) { rlo = rhi = r; dirty = true; }
                else if (r < rlo) { rlo = r; dirty = true; }
                else if (r > rhi) { rhi = r; dirty = true; }
                if (x > maxv) { maxv = x; tied.Clear(); tied.Add(r); dirty = true; }
                else if (x == maxv) { tied.Add(r); dirty = true; }
                if (dirty) poc = tied.OrderBy(q => Math.Abs(2 * q - (rlo + rhi))).ThenBy(q => q).First();
            }
            // The levels the engine knows at New York wall seconds et (botlab/levels.py known_at): the prior day's (given), the
            // overnight from 09:30, the initial balance from 10:30, the VWAP and the developing POC so far.
            public List<double> Known(double et, IEnumerable<double> prior, double tick) { return Known(et, prior, tick, null); }
            // 0.9.2: only the session's levels named in only (ONH, ONL, IBH, IBL, VWAP, dPOC; null: all six), each as known at et
            public List<double> Known(double et, IEnumerable<double> prior, double tick, ICollection<string> only)
            {
                List<double> k = new List<double>(prior);
                long tod = ((long)Math.Floor(et)) % 86400;
                bool rth = tod >= RthOpen && tod < 64800;
                Func<string, bool> on = x => only == null || only.Contains(x);
                if (rth && !double.IsNaN(onH)) { if (on("ONH")) k.Add(onH); if (on("ONL")) k.Add(onL); }
                if (rth && tod >= IbEnd && !double.IsNaN(ibH)) { if (on("IBH")) k.Add(ibH); if (on("IBL")) k.Add(ibL); }
                if (v > 0 && on("VWAP")) k.Add(pv / v);
                if (poc != long.MinValue && on("dPOC")) k.Add(Math.Round(poc * tick, 10));
                return k;
            }
        }

        internal sealed class EngBars
        {
            public EngRange Range40 = new EngRange(40);
            public EngAtr Atr1 = new EngAtr(1), Atr5 = new EngAtr(5);
            public EngProfile Profile = new EngProfile();
            public List<long[]> LastFin;     // the Range bars the root's last trade finished (a split's arm may come with that trade)
            public EngBars Clone() { return new EngBars { Range40 = Range40.Clone(), Atr1 = Atr1.Clone(), Atr5 = Atr5.Clone(), Profile = Profile.Clone(), KeepRecent = KeepRecent }; }
            public bool KeepRecent = true;   // the review, B2: off for the rebuild's scratch bars (nothing reads their recent trades)
            // 0.7.0 (the review, S2 and c): the last RecentSec seconds' finished Range bars and trades, each with its trade's time, so a
            // fill report that comes after the market data reads what came at or after the fill's own execution time
            public const double RecentSec = 60;
            private readonly Queue<double[]> recentFin = new Queue<double[]>(), recentTrades = new Queue<double[]>();   // the review, B2: a queue (O(1) at the front)
            // The review, R3: the bars a split's first target's fill reads: those finished after its execution time (et, the execution's
            // stamp) by more than EngStampSec, and those within EngStampSec of it whose finishing trade is at or through its target (the
            // execution's stamp and the feed's times differ by a little); each {open, high, low, close} in ticks.
            public List<long[]> FinSince(double et, double target, bool buy)
            {
                return recentFin.Where(x => AfterFirst(x[0], x[5], et, target, buy)).Select(x => new[] { (long)x[1], (long)x[2], (long)x[3], (long)x[4] }).ToList();
            }
            // the best price (highest for a buy) of the trades at or after et, NaN with none
            public double BestSince(double et, bool buy) { double b = double.NaN; foreach (double[] x in recentTrades) if (x[0] >= et && (double.IsNaN(b) || (buy ? x[1] > b : x[1] < b))) b = x[1]; return b; }
            // 0.9.2 (the review): the best price of the trades at or after et and before to (a bar's end), NaN with none
            public double BestBetween(double et, double to, bool buy) { double b = double.NaN; foreach (double[] x in recentTrades) if (x[0] >= et && x[0] < to && (double.IsNaN(b) || (buy ? x[1] > b : x[1] < b))) b = x[1]; return b; }
            private void Recent(double et, double price, List<long[]> fin)
            {
                if (!KeepRecent) return;
                recentTrades.Enqueue(new[] { et, price });
                if (fin != null) foreach (long[] q in fin) recentFin.Enqueue(new double[] { et, q[0], q[1], q[2], q[3], price });
                while (recentTrades.Count > 0 && recentTrades.Peek()[0] < et - RecentSec) recentTrades.Dequeue();
                while (recentFin.Count > 0 && recentFin.Peek()[0] < et - RecentSec) recentFin.Dequeue();
            }
            // One trade in (d its session, et New York wall seconds): the Range bars it finished (own ones), and whether it completed a
            // 1 and a 5 minute bar (StrategyTrade's feed, one place).
            public List<long[]> Trade(long d, double et, double price, long vol, out bool done1, out bool done5)
            {
                const double tk = 0.25;
                long P = (long)Math.Floor(price / tk + 0.5), ms = (long)Math.Round(et * 1000);
                List<long[]> fin = Range40.Trade(d, P);
                LastFin = fin;
                done1 = Atr1.Trade(d, ms, price);
                done5 = Atr5.Trade(d, ms, price);
                Profile.Trade(et, price, vol, tk);
                Recent(et, price, fin);
                return fin;
            }
            public void Reset() { Range40.Reset(); Atr1.Reset(); Atr5.Reset(); Profile.Reset(); LastFin = null; }
            public void SessionOpen(long d) { Range40.SessionOpen(d); Atr1.SessionOpen(d); Atr5.SessionOpen(d); Profile.SessionOpen(); }
        }
        private static readonly Dictionary<string, EngBars> EngByRoot = new Dictionary<string, EngBars>();   // StratLock
        // 0.7.1 (a trading PC, 2026-12-04: "ZB: the engine's own bars from NinjaTrader's history did not match the live trades"): the
        // engine's own bars, and their rebuild from NinjaTrader's history, are kept for the agent channel's roots only, the shared
        // contracts with a 0.25 tick (an agent may trade no other, RulesProblem; the pieces need a 0.25 tick, PiecesFourProblem's N2).
        // Before, every root ChartBridge serves built them (on a 0.25 tick, wrong for ZB, YM, GC or RTY) and asked NinjaTrader for its
        // whole session's history every 2 minutes through the shared bars gate, warned at each ask and raised the alarm at the 15th.
        internal static readonly HashSet<string> EngRoots = new HashSet<string>(StringComparer.Ordinal) { "NQ", "MNQ", "ES", "MES" };
        private static readonly Dictionary<string, bool> EngRootIs = new Dictionary<string, bool>();   // StratLock: EngRoot's answer, per root
        // One of EngRoots, and (belt and braces) its served instrument's tick 0.25 when the instrument is at hand.
        internal static bool EngRoot(string root)
        {
            if (root == null || !EngRoots.Contains(root)) return false;
            Instrument inst = ChartBridgeServer.ServedInstrumentFor(root);
            return inst == null || inst.MasterInstrument == null || Math.Abs(inst.MasterInstrument.TickSize - 0.25) <= 1e-12;
        }
        private static EngBars EngOf(string root) { EngBars b; if (!EngByRoot.TryGetValue(root, out b)) { b = new EngBars(); EngByRoot[root] = b; } return b; }
        // For the agent channel's plan checks (StratLock taken here): whether each kind is the engine's own now.
        internal static bool EngRangeProven(string root) { lock (StratLock) { EngBars b; return EngByRoot.TryGetValue(root ?? "", out b) && b.Range40.Proven; } }
        internal static bool EngSessionProven(string root, int minutes) { lock (StratLock) { EngBars b; return EngByRoot.TryGetValue(root ?? "", out b) && (minutes == 5 ? b.Atr5 : b.Atr1).Proven && b.Profile.Proven; } }
        // For the agent channel's welcome: held now, or none seen yet while the market is shut (17:00 to 18:00 New York), so the
        // session's first trade comes next and they hold from it. A runner that starts then is not refused for the whole session.
        internal static bool EngWelcome(string root, bool session)
        {
            if (!EngRoot(root)) return false;   // 0.7.1: no engine bars for any other root, ever
            if (session ? EngSessionProven(root, 1) && EngSessionProven(root, 5) : EngRangeProven(root)) return true;
            lock (StratLock) { if (EngByRoot.ContainsKey(root ?? "")) return false; }
            double et = EtNowSeconds();
            if (double.IsNaN(et)) return false;
            long tod = ((long)Math.Floor(et)) % 86400;
            return tod >= 61200 && tod < 64800;
        }


        // ---------------------------------------------------------- 0.7.0: the backfill of the engine's own bars (Anthony 2026-12-03)
        // Anthony on a refusal for the rest of the session after a restart: "why would we refuse it for the rest of the day just bc
        // of a restart or a disconnection?". After a start part way into a session, or a feed drop (the session's bars and levels
        // not ChartBridge's own), the first live trade asks NinjaTrader for the session's trades from its open (NinjaTrader's own
        // tick history: the source the NQ tick file's final pull is checked against, second by second, before the master day is
        // kept). From them the Range 40 bars, the 1 and 5 minute bars with their ATR(14) and the session's levels are built exactly
        // as from live trades, and checked before they are trusted (the review, R1: EngMatch): the live trades held since the gap
        // must be the history's very trades (0.7.1: each paired with a history trade of its price and volume within EngMatchSec, in any
        // order, few history trades left unpaired, over EngOverlapMinSec at least).
        // Until then (asked again while the overlap is too short or not caught up, or after a check that failed, then with a fresh
        // overlap; 0.7.1: 2, 4 and 8 minutes apart, then every 15, a quiet note each), and for the rest of the session when
        // EngAsksMax checks have failed or EngWaitsMax answers decided nothing (an alarm), the pieces stay refused
        // by name and a running trail keeps its stop. Once it passes, the bars are
        // the history's to the gap and the live trades' since, and every running trail takes the moves it missed (the trades of the
        // gap, through its own rule), sent as any move. The history source is a hook (EngHistory): NinjaTrader's tick request
        // through the gate (ChartBridge.cs), or the harness's.
        public const double EngFillEveryMs = 120000;
        // 0.7.1 (the review of 1aba5f6, S1: up to 45 asks of the whole session through the shared gate, for up to 4 roots): the
        // next ask after the asks so far: 2 minutes after the first, then 4, then 8, then every 15
        internal static double EngNextMs(int asks) { return asks <= 1 ? EngFillEveryMs : asks == 2 ? 2 * EngFillEveryMs : asks == 3 ? 4 * EngFillEveryMs : 900000; }
        private static string EngAgainIn(EngFill f) { return "asked again in " + (EngNextMs(f.Asks) / 1000).ToString("0", CultureInfo.InvariantCulture) + " s"; }
        public const double EngOpenSec = 5;     // the review, S3 and R2: a first trade this long after 18:00 at most is the session's open
        public const double EngStampSec = 0.2;  // the review, R3: an execution's stamp against the feed's times
        // The review, R3 (and the reviewer's last check, the catch-up's split arm): a trade at et, price, counts as after a split's
        // first target filled at firstEt (target its price, NaN not known) when it is more than EngStampSec after it, or within
        // EngStampSec of it and at or through the target (the execution's stamp and the feed's times differ a little).
        internal static bool AfterFirst(double et, double price, double firstEt, double target, bool buy)
        {
            return et > firstEt + EngStampSec || (et >= firstEt - EngStampSec && (double.IsNaN(target) || (buy ? price >= target - 1e-9 : price <= target + 1e-9)));
        }
        // 0.7.1: the second around a live trade the check reads: the skew's sample (a price and volume once within it), a hole (two
        // history trades over twice this apart with a live trade inside), the history's end (a live trade this near it may be
        // beyond it); the twin itself is within EngPairSec of the live time plus the skew
        public const double EngMatchSec = 1;
        public const double EngMissMax = 0.01;   // 0.7.1: the share of the overlap's history trades with no live twin, at most (the
                                                 // evidence is trades out of order, not missing; more would let spurious prints through)
        public const double EngCheckSec = 120;   // 0.7.1: the overlap checked, from the first live trade (the history after the gap is unused)
        public const double EngHoleOldSec = 600; // 0.7.1: a hole in the history this much older than its end will not fill: a failed check
        // 0.7.1 (the review of 55fc527): a live trade's twin is within this of its time plus the feeds' skew (measured: the history
        // 4 ms early to 106 ms late, a spread of 110 ms around its middle; about three times that, for a news rush), and the skew
        // itself is held to within it
        public const double EngPairSec = 0.3;
        public const int EngStartsMax = 16;      // 0.7.1: the starts tried for each price and volume (its history trades nearest its first live one)
        public const double EngOverlapMinSec = 60;   // the review, R1: the overlap the rebuild's check reads, at least
        public const int EngAsksMax = 15;       // the review: checks that fail before the rebuild gives up (an alarm); 0.7.1: failed checks only
        // 0.7.1 (2026-12-04, the jobs report's rush: NQ's history 35 s short of the live trades at ask 8): an answer that decides
        // nothing (NinjaTrader's history not had, not reaching 60 s past the gap, or a hole where the live feed has trades) is not a
        // failed check and does not use up EngAsksMax; such answers are counted on their own, up to EngWaitsMax (with the asks backed
        // off to every 15 minutes, about two and a half hours), then the alarm (a history that has not caught up by then is not a
        // rush's lag, and the shared gate is not asked forever)
        public const int EngWaitsMax = 12;
        private static bool FeedDroppedThisRun;  // the review, R2: any feed drop since this run began (a run's first trade is then never an open)
        private static readonly Dictionary<string, bool[]> EngTold = new Dictionary<string, bool[]>();   // StratLock: {rangeBars, sessionBars} last said
        public static Func<double> RunStartEtForHarness;   // test hook: when this run began listening (New York wall seconds)
        private static double RunStartEt() { Func<double> h = RunStartEtForHarness; double v = h != null ? h() : ChartBridgeServer.ListeningSinceEt; return double.IsNaN(v) ? double.PositiveInfinity : v; }
        public const int EngFillHeldMax = 3000000;
        internal sealed class EngFill
        {
            public string Root;
            public long Day;
            public double FromEt, OpenEt;             // the first live trade after the gap; the session's open (18:00 New York)
            public readonly List<double[]> Held = new List<double[]>();   // {et, price, volume} of every live trade since FromEt (let go after a failed check)
            public bool InFlight, Done;
            public double AskedMs = double.MinValue;
            public int Asks;
            public int Fails, Waits;                  // 0.7.1: checks that failed (EngAsksMax), answers that decided nothing (EngWaitsMax)
            // 0.7.1 (the review of 1aba5f6, S1): the history had before KeptTo (a minute before the gap), kept, so a later ask pulls
            // only from KeptTo to now through the shared gate, not the whole session again
            public List<double[]> Kept;
            public double KeptTo = double.NaN;
            public string Failed, State = "asking NinjaTrader for the session's trades";
        }
        private static readonly Dictionary<string, EngFill> EngFills = new Dictionary<string, EngFill>();   // StratLock
        // (root, from et, to et, answer(trades {et, price, volume} oldest first, or null with why)); null: EngHistoryAsk, NinjaTrader's
        public static Action<string, double, double, Action<List<double[]>, string>> EngHistory;

        // StratLock held, a live trade while the root's session bars are not its own: kept, and the fill to ask returned when due.
        private static EngFill EngGapLocked(string root, long d, double et, double price, long vol, double now)
        {
            EngFill f;
            if (!EngFills.TryGetValue(root, out f) || f.Day != d || f.Done)
            {
                f = new EngFill { Root = root, Day = d, FromEt = et, OpenEt = d * 86400.0 - 21600 };
                EngFills[root] = f;
            }
            if (f.Failed != null) return null;
            if (f.Held.Count == 0) f.FromEt = et;   // the first live trade after the gap, or after a failed check (a fresh overlap)
            if (f.Held.Count >= EngFillHeldMax) { f.Failed = "over " + EngFillHeldMax + " live trades held while it waited"; f.State = "failed: " + f.Failed; return null; }
            f.Held.Add(new[] { et, price, vol });
            if (f.InFlight || now - f.AskedMs < EngNextMs(f.Asks)) return null;
            f.InFlight = true; f.AskedMs = now; f.Asks++;
            return f;
        }

        private static void EngAsk(EngFill f)
        {
            Action<string, double, double, Action<List<double[]>, string>> h = EngHistory ?? EngHistoryAsk;
            double to, from;
            lock (StratLock) { to = f.Held.Count > 0 ? f.Held[f.Held.Count - 1][0] : f.FromEt; from = double.IsNaN(f.KeptTo) ? f.OpenEt : f.KeptTo; }
            try { h(f.Root, from, to, (trades, why) => EngAnswer(f, trades, why)); }
            catch (Exception ex) { EngAnswer(f, null, "the request failed: " + ex.Message); }
        }

        // The answer: checked, then trusted or not (see above). Off NinjaTrader's thread. The review, B2: the rebuild runs off
        // StratLock from a snapshot of the live trades held; the lock is taken only to read that snapshot and, once held, to swap
        // the bars in with the trades that came since and give the running trails their missed moves.
        // The reviewer's last check (2026-12-04): the fill stays InFlight until the answer has been dealt with (a finally), so no
        // second ask goes out while this one builds off the lock; a second answer that failed would let the held trades go under it.
        internal static void EngAnswer(EngFill f, List<double[]> hist, string why)
        {
            try { EngAnswerBody(f, hist, why); }
            finally { lock (StratLock) f.InFlight = false; }
        }
        public static Action<string> EngBuildingForHarness;   // test hook: called off the lock, before the rebuild's check and build
        private static void EngAnswerBody(EngFill f, List<double[]> hist, string why)
        {
            string alarm = null, said = null;
            List<double[]> live, kept = null;
            double keptTo = double.NaN;
            List<KeyValuePair<MEntry, MPair>> trails = new List<KeyValuePair<MEntry, MPair>>();
            double from = double.PositiveInfinity;
            lock (StratLock)
            {
                EngFill cur;
                if (!EngFills.TryGetValue(f.Root, out cur) || cur != f || f.Done || f.Failed != null) return;
                if (why != null || hist == null || f.Held.Count == 0) { f.Waits++; f.State = "NinjaTrader's history not had (" + (why ?? "no answer") + "); " + EngAgainIn(f) + " (wait " + f.Waits + " of " + EngWaitsMax + ")"; alarm = EngAskedOut(f); }
                live = new List<double[]>(f.Held);
                kept = f.Kept; keptTo = f.KeptTo;
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.Root == f.Root && m.S != null && !m.NoMoves && EngTrail(m.S))
                        foreach (MPair p in m.Pairs)
                        {
                            trails.Add(new KeyValuePair<MEntry, MPair>(m, p));
                            double since = p.FillEt > 0 ? p.FillEt : p.SinceEt;
                            if (since > 0 && since < from) from = since;
                        }
            }
            if (alarm != null) { Alarm(alarm); return; }
            if (why != null || hist == null || live.Count == 0) return;
            // off the lock: the check, the bars at the gap and the catch-up's trades
            Action<string> building = EngBuildingForHarness;
            if (building != null) building(f.Root);
            List<double[]> h = kept != null ? new List<double[]>(kept) : new List<double[]>();
            h.AddRange(hist.Where(x => x[0] >= f.OpenEt && SessionDay(x[0]) == f.Day && (double.IsNaN(keptTo) || x[0] >= keptTo)));
            h = h.Select((x, i) => new KeyValuePair<int, double[]>(i, x)).OrderBy(p => p.Value[0]).ThenBy(p => p.Key).Select(p => p.Value).ToList();   // in time order (stable)
            int k;
            List<int> tape;
            string verdict = EngMatch(h, live, out k, out tape);
            if (verdict != null && !verdict.StartsWith("failed"))
            {
                // S1: after a wait only (the review of 55fc527: never history from a failed check), keep the history before a minute
                // ahead of this overlap's first live trade; the next ask pulls from there
                double cut = live.Min(x => x[0]) - 60;
                if ((double.IsNaN(keptTo) || cut > keptTo) && h.Count > 0 && h[h.Count - 1][0] >= cut)
                {
                    List<double[]> keep = h.Where(x => x[0] < cut).ToList();
                    lock (StratLock) { if (EngCurrent(f)) { f.Kept = keep; f.KeptTo = cut; } }
                }
            }
            if (verdict != null && !verdict.StartsWith("failed"))
            {
                // 0.7.1: NinjaTrader's history has not caught up (or is not long enough yet): the live trades are kept, asked again, a
                // quiet note in the Output window (no banner), not a failed check
                string waitNote = null;
                lock (StratLock)
                {
                    if (EngCurrent(f))
                    {
                        f.Waits++;
                        f.State = verdict + "; " + EngAgainIn(f) + " (wait " + f.Waits + " of " + EngWaitsMax + ")";
                        alarm = EngAskedOut(f);
                        if (alarm == null) waitNote = "NOTE: " + f.Root + ": the engine's own bars wait for NinjaTrader's history (" + f.State + "); until then the Range 40 trail, the ATR trail and the first target at the nearest level stay refused, and a running trail keeps its stop";
                    }
                }
                if (alarm != null) Alarm(alarm); else if (waitNote != null) ChartBridgeServer.Log(waitNote);
                return;
            }
            if (verdict != null)
            {
                // Anthony 2026-12-03 ("why would we refuse it for the rest of the day just bc of a restart or a disconnection?"): a
                // failed check is a warning, not the session's alarm. The live trades held so far are let go and the next ask checks
                // a fresh overlap: the live trades seen after this answer against a new pull of the history (the same strict check).
                // Only when the gap's failed checks reach EngAsksMax is it the alarm, refused for the session. 0.7.1 (Anthony trading
                // live, 2026-12-04: a banner every 2 minutes per root is a nuisance): a failed check is a quiet note in the Output
                // window, no banner; the one banner is the alarm.
                string warn = null;
                lock (StratLock)
                {
                    if (!EngCurrent(f)) return;
                    f.Held.Clear(); f.FromEt = double.NaN;
                    f.Kept = null; f.KeptTo = double.NaN;   // the review of 55fc527, S1: the next ask pulls the whole session again
                    f.Fails++;
                    f.State = verdict + "; " + EngAgainIn(f) + " with the live trades after it (failed check " + f.Fails + " of " + EngAsksMax + ")";
                    alarm = EngAskedOut(f);
                    if (alarm == null) warn = "NOTE: " + f.Root + ": the engine's own bars from NinjaTrader's history did not match the live trades (" + verdict.Substring(8) + "); " + EngAgainIn(f) + " with the live trades after it (failed check " + f.Fails + " of " + EngAsksMax + "); until then the Range 40 trail, the ATR trail and the first target at the nearest level stay refused, and a running trail keeps its stop";
                }
                if (alarm != null) Alarm(alarm); else ChartBridgeServer.Log(warn);
                return;
            }
            // held: the history's bars to the gap (the engine's own tape), the live trades' after it
            EngBars at = new EngBars { KeepRecent = false };
            at.SessionOpen(f.Day);
            bool d1, d5;
            foreach (int q in tape) at.Trade(f.Day, h[q][0], h[q][1], (long)h[q][2], out d1, out d5);
            EngBars eb = at.Clone();
            eb.KeepRecent = true;
            foreach (double[] x in live) eb.Trade(f.Day, x[0], x[1], (long)x[2], out d1, out d5);
            // the catch-up's trades: the history's to the gap from the earliest running trail's start, then the live trades held
            EngBars replay = new EngBars { KeepRecent = false };
            replay.SessionOpen(f.Day);
            List<EngEv> evs = new List<EngEv>();
            foreach (int q in tape) { EngEv e = EngEvOf(replay, f.Day, h[q], true); if (trails.Count > 0 && h[q][0] > from) evs.Add(e); }
            foreach (double[] x in live) evs.Add(EngEvOf(replay, f.Day, x, false));
            double tr = live[0][0];
            lock (StratLock)
            {
                if (!EngCurrent(f)) return;
                for (int q = live.Count; q < f.Held.Count; q++)   // the live trades that came while it was rebuilt
                {
                    double[] x = f.Held[q];
                    eb.Trade(f.Day, x[0], x[1], (long)x[2], out d1, out d5);
                    evs.Add(EngEvOf(replay, f.Day, x, false));
                }
                // every running trail (the ones the snapshot saw, and any placed since: they read the live trades after their fill)
                List<KeyValuePair<MEntry, MPair>> now = new List<KeyValuePair<MEntry, MPair>>();
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.Root == f.Root && m.S != null && !m.NoMoves && EngTrail(m.S))
                        foreach (MPair p in m.Pairs) now.Add(new KeyValuePair<MEntry, MPair>(m, p));
                foreach (KeyValuePair<MEntry, MPair> mp in now)
                {
                    MPair p = mp.Value;
                    if (p.FillEt > 0 && p.FillEt < tr)
                    {
                        // its best again from the fill's own trade (the last of the history at or before its fill), then in order
                        double at0 = double.NaN;
                        foreach (double[] x in h) { if (x[0] > p.FillEt) break; at0 = x[1]; }
                        p.TrailBest = double.IsNaN(at0) ? p.Fill : at0;
                    }
                    // the review, B1: the catch-up arms from its own trades; after a restart armed only when the saved best had reached
                    // the arm; a split's runner armed from its first target's execution time, none when that time is not known
                    StratParams sp = mp.Key.S;
                    double tick = mp.Key.Instrument.MasterInstrument.TickSize;
                    p.ReplayArmed = p.FillEt <= 0 && !sp.FirstBe && !double.IsNaN(p.SavedBest) &&
                                    Math.Round((mp.Key.Buy ? p.SavedBest - p.Fill : p.Fill - p.SavedBest) / tick, 6) >= BeAfterOf(sp, p.Fill, mp.Key.Buy, tick);
                    bool skipRange = sp.RangeTrail > 0 && sp.FirstBe && mp.Key.FirstOff && double.IsNaN(mp.Key.FirstOffEt);
                    double since = p.FillEt > 0 ? p.FillEt : p.SinceEt;
                    if (!skipRange)
                        foreach (EngEv e in evs)
                        {
                            if (e.Hist ? !(since > 0 && e.Et > since) : (since > 0 && e.Et <= since)) continue;
                            TrailDue(mp.Key, p, e.Price, e.Fin, TrailMinutes(sp) == 5 ? e.A5 : e.A1, e.Et);
                            if (p.TrailBest == 0 || (mp.Key.Buy ? e.Price > p.TrailBest : e.Price < p.TrailBest)) p.TrailBest = e.Price;
                        }
                    if (p.ReplayArmed) p.RtArmed = true;
                }
                EngByRoot[f.Root] = eb;
                EngTold[f.Root] = new[] { eb.Range40.Proven, eb.Atr1.Proven && eb.Atr5.Proven && eb.Profile.Proven };
                f.Done = true; f.Held.Clear();
                f.State = "done: rebuilt from NinjaTrader's history (from " + EtClock(f.OpenEt) + ", the gap at " + EtClock(tr) + ") and checked: the same trades over " + Math.Round(h[h.Count - 1][0] - tr) + " s";
                said = f.Root + ": the engine's own bars rebuilt from NinjaTrader's history and checked against the live trades (the same trades over their overlap): the trails and the nearest level run again";
            }
            ChartBridgeServer.Log(said);
            try { ChartBridgeAgents.EngineBarsChanged(); } catch (Exception) { }   // the welcome says it at once
        }

        private static bool EngCurrent(EngFill f) { EngFill cur; return EngFills.TryGetValue(f.Root, out cur) && cur == f && !f.Done && f.Failed == null; }
        // StratLock held: the asks are used up (EngAsksMax): failed, its alarm text; else null.
        private static string EngAskedOut(EngFill f)
        {
            if ((f.Fails < EngAsksMax && f.Waits < EngWaitsMax) || f.Done || f.Failed != null) return null;
            f.Failed = (f.Fails >= EngAsksMax ? "not proven in " + EngAsksMax + " checks of NinjaTrader's history, each failed" : "NinjaTrader's history did not catch up with the live trades in " + EngWaitsMax + " asks") + " (" + f.State + ")"; f.State = "failed: " + f.Failed; f.Held.Clear();
            return f.Root + ": the engine's own bars could not be rebuilt from NinjaTrader's history: " + f.Failed + "; the Range 40 trail, the ATR trail and the first target at the nearest level stay refused this session, and a running trail keeps its stop";
        }

        // The review, R1, and 0.7.1 (a trading PC, 2026-12-04, around the 08:30 jobs report: "ES: ... differ over their overlap (at
        // 08:31:28: history 7393.5 x 1 at 08:31:28, live 7393.25 x 1)", ask 4 of 15; MNQ the same at 08:30:49, ask 5 of 15): the
        // rebuild's check, on what NinjaTrader's history can prove. The same trades come in both feeds, but in a fast market the two
        // order and stamp them differently within the same second, so 0.7.0's rule (the same trades in the same order, each within
        // 0.15 s) failed every ask. Now, over the first EngCheckSec of the overlap (the history after the gap is never used: the bars
        // are the history's to the gap and the live trades' after it), every live trade is paired, one to one, with a history trade
        // of the same price and the same volume, in any order across prices and volumes:
        //  - the feeds' skew (the history's time less the live feed's; measured -4 to +106 ms) is the mean of the middle half over
        //    live trades whose price and volume occur once in the history within EngMatchSec of them, held to within EngPairSec (0
        //    with under 5);
        //  - for each price and volume, its live trades in time order take its history trades in time order (two trades of one
        //    price and volume cannot be told apart, so this order is the pairing), each the earliest free one within EngPairSec of
        //    the live time plus the skew (a history trade passed over is one the live feed missed): from a given start this pairs
        //    as many as any pairing can. Its start, among its history trades nearest its first live trade (EngStartsMax), is the
        //    one that leaves the fewest live trades unpaired and whose pairs' mean offset is nearest the skew (a start one trade
        //    early or late shifts every pair by one spacing), so the history trades of that price and volume before the gap, and
        //    only they, go to the tape, even when such trades come a few ms apart;
        //  - a live trade within EngMatchSec of the history's end may be beyond it and is not asked to pair.
        // The engine's tape to the gap (tape): every history trade before its price and volume's first paired one and before the
        // first live trade's twin plus EngPairSec (a price and volume the checked live trades never had: before that twin), so a
        // second reshuffled across the gap is neither counted twice nor lost. History trades after it with no live twin are allowed
        // up to EngMissMax of the history's trades there (more: the wrong contract or a broken history); a price off the 0.25
        // tick, in either, is refused; and the history reaches at least EngOverlapMinSec past the first live trade. A history that
        // ends before that, or has a hole where the live feed traded, has not caught up (NinjaTrader's history in a news rush):
        // that answer waits, unless the hole is over EngHoleOldSec older than the history's end (then the history will never have
        // those trades: a failed check, so the next ask has a fresh overlap). k: the first live trade's twin. About linear, on
        // integer keys made once (the review of 1aba5f6, B1).
        // null: held, k and tape (history indices, in order); "failed: why"; else why it waits.
        internal static string EngMatch(List<double[]> h, List<double[]> live, out int k) { List<int> tape; return EngMatch(h, live, out k, out tape); }
        internal static string EngMatch(List<double[]> h, List<double[]> live, out int k, out List<int> tape)
        {
            k = -1; tape = null;
            if (live.Count == 0) return "no live trade held yet";
            int nh = h.Count, nl = live.Count;
            for (int q = 0; q < nh; q++) if (OffTick(h[q][1])) return "failed: NinjaTrader's history has a price off the 0.25 tick (" + R17(h[q][1]) + " at " + EtClock(h[q][0]) + ")";
            for (int i = 0; i < nl; i++) if (OffTick(live[i][1])) return "failed: a live trade's price is off the 0.25 tick (" + R17(live[i][1]) + " at " + EtClock(live[i][0]) + ")";
            int[] lo = new int[nl];
            double[] lt = new double[nl];
            for (int i = 0; i < nl; i++) { lo[i] = i; lt[i] = live[i][0]; }
            Array.Sort((double[])lt.Clone(), lo);
            Array.Sort(lt);
            double tr = lt[0];
            if (nh == 0 || h[nh - 1][0] < tr + EngOverlapMinSec) return "NinjaTrader's history does not reach " + EngOverlapMinSec + " s past the live trades yet";
            double hLast = h[nh - 1][0];
            double checkTo = Math.Min(tr + EngCheckSec, hLast);
            int qa = LowerBound(h, tr - EngMatchSec), qz = qa;
            while (qz < nh && h[qz][0] <= checkTo + EngMatchSec) qz++;   // the history read: [qa, qz)
            for (int q = Math.Max(qa - 1, 0); q + 1 < qz; q++)
            {
                if (h[q + 1][0] - h[q][0] <= 2 * EngMatchSec) continue;
                int i = Array.BinarySearch(lt, h[q][0] + EngMatchSec + 1e-6);
                if (i < 0) i = ~i;
                if (i < nl && lt[i] < h[q + 1][0] - EngMatchSec - 1e-6 && lt[i] <= checkTo)
                {
                    string at = "no trade in it from " + EtClock(h[q][0]) + " to " + EtClock(h[q + 1][0]) + ", where the live feed has trades";
                    if (hLast - h[q + 1][0] > EngHoleOldSec) return "failed: NinjaTrader's history and the live trades differ over their overlap (" + at + ", and its history " + R17(EngHoleOldSec / 60) + " minutes on still has none)";
                    return "NinjaTrader's history has not caught up with the live trades (" + at + ")";
                }
            }
            if (qz <= qa) return "failed: NinjaTrader's history and the live trades differ over their overlap (no history trade near the first live trade)";
            // integer keys, once, and each price and volume's history trades (members, their times mt) and live trades, in order
            int w = qz - qa;
            Dictionary<long, int> gid = new Dictionary<long, int>();
            int[] grp = new int[w];
            for (int q = 0; q < w; q++) { long key = TradeKey(h[qa + q]); int g; if (!gid.TryGetValue(key, out g)) { g = gid.Count; gid[key] = g; } grp[q] = g; }
            int ng = gid.Count;
            int[] gStart = new int[ng + 1], members = new int[w], rank = new int[w];
            for (int q = 0; q < w; q++) gStart[grp[q] + 1]++;
            for (int g = 0; g < ng; g++) gStart[g + 1] += gStart[g];
            int[] fill = new int[ng];
            for (int q = 0; q < w; q++) { int g = grp[q]; rank[q] = gStart[g] + fill[g]; members[gStart[g] + fill[g]++] = q; }
            for (int g = 0; g < ng; g++) Array.Sort(members, gStart[g], gStart[g + 1] - gStart[g], Comparer<int>.Create((x, y) => { int c = h[qa + x][0].CompareTo(h[qa + y][0]); return c != 0 ? c : x.CompareTo(y); }));
            for (int m = 0; m < w; m++) rank[members[m]] = m;
            double[] mt = new double[w];
            for (int m = 0; m < w; m++) mt[m] = h[qa + members[m]][0];
            int nc = 0;
            while (nc < nl && lt[nc] <= checkTo) nc++;
            int[] lg = new int[nc];
            for (int c = 0; c < nc; c++) { int g; lg[c] = gid.TryGetValue(TradeKey(live[lo[c]]), out g) ? g : -1; }
            int[] lCount = new int[ng + 1], lMem = new int[nc], lFill = new int[ng];
            for (int c = 0; c < nc; c++) if (lg[c] >= 0) lCount[lg[c] + 1]++;
            for (int g = 0; g < ng; g++) lCount[g + 1] += lCount[g];
            for (int c = 0; c < nc; c++) if (lg[c] >= 0) lMem[lCount[lg[c]] + lFill[lg[c]]++] = c;
            // the skew
            List<double> offs = new List<double>();
            for (int c = 0; c < nc; c++)
            {
                int g = lg[c];
                if (g < 0) continue;
                int l1 = LowerBound(mt, gStart[g], gStart[g + 1], lt[c] - EngMatchSec - 1e-6), h1 = LowerBound(mt, gStart[g], gStart[g + 1], lt[c] + EngMatchSec + 1e-6);
                if (h1 - l1 == 1) offs.Add(mt[l1] - lt[c]);
            }
            double skew = 0;
            if (offs.Count >= 5)
            {
                offs.Sort();   // the mean of the middle half
                int o1 = offs.Count / 4, o2 = offs.Count - offs.Count / 4;
                double sum = 0;
                for (int o = o1; o < o2; o++) sum += offs[o];
                skew = Math.Max(-EngPairSec, Math.Min(EngPairSec, sum / (o2 - o1)));
            }
            // each price and volume: its first history trade paired (the best fit), then in order, the earliest free in the window
            const double eps = 1e-6;
            int[] first = new int[ng];
            bool[] paired = new bool[w];
            int[] twinOf = new int[nc];
            for (int c = 0; c < nc; c++) twinOf[c] = -1;
            for (int g = 0; g < ng; g++)
            {
                first[g] = -1;
                int la = lCount[g], lb = lCount[g + 1];
                if (la == lb) continue;
                double c0 = lt[lMem[la]] + skew;
                int a = gStart[g], b = gStart[g + 1];
                // the starts: its history trades within EngPairSec of its first live trade's time plus the skew, the EngStartsMax nearest
                List<int> cands = new List<int>();
                for (int m = LowerBound(mt, a, b, c0 - EngPairSec - eps); m < b && mt[m] <= c0 + EngPairSec + eps; m++) cands.Add(m);
                if (cands.Count > EngStartsMax) { cands.Sort((x, y) => Math.Abs(mt[x] - c0).CompareTo(Math.Abs(mt[y] - c0))); cands.RemoveRange(EngStartsMax, cands.Count - EngStartsMax); cands.Sort(); }
                int best = -1, bestUnp = int.MaxValue;
                double bestErr = double.PositiveInfinity;
                foreach (int m in cands)
                {
                    int unp;
                    double err = PairGroup(mt, la, lb, lMem, lt, skew, m, b, hLast, null, null, null, out unp);
                    if (unp < bestUnp || (unp == bestUnp && err < bestErr - 1e-12)) { best = m; bestUnp = unp; bestErr = err; }
                }
                first[g] = best;   // -1: its first live trade has no twin (said below)
                if (best >= 0) { int unp; PairGroup(mt, la, lb, lMem, lt, skew, best, b, hLast, members, paired, twinOf, out unp); }
            }
            for (int c = 0; c < nc; c++)
            {
                if (twinOf[c] >= 0 || lt[c] > hLast - EngMatchSec) continue;   // paired, or maybe beyond the history asked for
                double[] b0 = live[lo[c]];
                return "failed: NinjaTrader's history and the live trades differ over their overlap (at " + EtClock(lt[c]) + ": live " + R17(b0[1]) + " x " + R17(b0[2]) + " has no trade of that price and volume in NinjaTrader's history within " + R17(EngPairSec) + " s of it)";
            }
            if (twinOf[0] < 0) return "failed: NinjaTrader's history and the live trades differ over their overlap (at " + EtClock(tr) + ": the first live trade after the gap is not in the history)";
            int k0 = twinOf[0];
            double edge = h[qa + k0][0] + EngPairSec;
            // the tape: everything before qa, then each trade before its price and volume's first paired one (or, with none, before
            // the first live trade's twin), and never at or after that twin plus EngPairSec
            List<int> tp = new List<int>(qa + 64);
            for (int q = 0; q < qa; q++) tp.Add(q);
            double overTo = Math.Min(checkTo, lt[nc - 1]) - EngMatchSec;
            int over = 0, miss = 0;
            for (int q = 0; q < w; q++)
            {
                int g = grp[q];
                double t = h[qa + q][0];
                bool before = first[g] >= 0 ? rank[q] < first[g] : q < k0;
                if (before && t < edge) { tp.Add(qa + q); continue; }
                if (q >= k0 && t <= overTo) { over++; if (!paired[q]) miss++; }
            }
            if (over > 0 && miss > EngMissMax * over)
                return "failed: NinjaTrader's history and the live trades differ over their overlap (" + miss + " of the history's " + over + " trades from " + EtClock(h[qa + k0][0]) + " have no live twin, over " + R17(EngMissMax * 100) + " percent)";
            k = qa + k0; tape = tp;
            return null;
        }
        // One price and volume's live trades (lMem la to lb, in time order) paired in order from its history trade m (to b), each
        // with the earliest free one within EngPairSec of its time plus the skew (history trades passed over: missed by the live
        // feed). Returns |the mean of (history time - (live time + skew))| over the pairs: near 0 when every pair is a trade and its
        // twin, about one spacing off when the pairs are shifted by one (in a burst, trades of one price and volume a few ms apart
        // cannot be told apart one by one, but over all of them the shift shows); and unp the live trades left with no twin
        // (those within EngMatchSec of the history's end not counted). With paired and twinOf, the pairs are kept.
        private static double PairGroup(double[] mt, int la, int lb, int[] lMem, double[] lt, double skew, int m, int b, double hLast, int[] members, bool[] paired, int[] twinOf, out int unp)
        {
            const double eps = 1e-6;
            int p = m, n = 0;
            double err = 0;
            unp = 0;
            for (int j = la; j < lb; j++)
            {
                int c = lMem[j];
                double ctr = lt[c] + skew;
                while (p < b && mt[p] < ctr - EngPairSec - eps) p++;
                if (p < b && mt[p] <= ctr + EngPairSec + eps)
                {
                    err += mt[p] - ctr; n++;
                    if (paired != null) { paired[members[p]] = true; twinOf[c] = members[p]; }
                    p++;
                }
                else if (lt[c] <= hLast - EngMatchSec) unp++;
            }
            return n == 0 ? double.PositiveInfinity : Math.Abs(err / n);
        }
        private static int LowerBound(double[] x, int a, int b, double v) { while (a < b) { int m = (a + b) >> 1; if (x[m] < v) a = m + 1; else b = m; } return a; }
        // a trade's key: its price in ticks and its volume (volumes under 10^7)
        private static long TradeKey(double[] x) { return (long)Math.Round(x[1] / 0.25) * 10000000L + (long)Math.Round(x[2]); }
        private static int LowerBound(List<double[]> h, double t) { int lo = 0, hi = h.Count; while (lo < hi) { int m = (lo + hi) >> 1; if (h[m][0] < t) lo = m + 1; else hi = m; } return lo; }
        private static bool OffTick(double price) { return Math.Abs(price / 0.25 - Math.Round(price / 0.25)) > 1e-6; }

        // One trade of the catch-up through the rebuilt bars: its price, the Range bars it finished and the 1 and 5 minute bars it
        // completed (each a snapshot of its ATR there).
        private sealed class EngEv { public double Et, Price; public List<long[]> Fin; public EngAtr A1, A5; public bool Hist; }
        private static EngEv EngEvOf(EngBars b, long d, double[] x, bool hist)
        {
            bool d1, d5;
            List<long[]> fin = b.Trade(d, x[0], x[1], (long)x[2], out d1, out d5);
            return new EngEv { Et = x[0], Price = x[1], Fin = fin, A1 = d1 ? b.Atr1.Clone() : null, A5 = d5 ? b.Atr5.Clone() : null, Hist = hist };
        }

        private static string EtClock(double et) { long s = ((long)Math.Floor(et)) % 86400; return (s / 3600).ToString("00", CultureInfo.InvariantCulture) + ":" + (s / 60 % 60).ToString("00", CultureInfo.InvariantCulture) + ":" + (s % 60).ToString("00", CultureInfo.InvariantCulture); }
        private static string R17(double v) { return double.IsNaN(v) ? "none" : v.ToString("R", CultureInfo.InvariantCulture); }

        // 0.7.0 (the review, N1): a fill's New York time: its execution's own (while it is delivered), else the root's last trade's,
        // else the PC's clock.
        private static double FillEtOf(string root)
        {
            double x = ChartBridgeServer.ExecUtcMs;
            if (!double.IsNaN(x)) return ChartBridgeTime.EtSeconds(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(x));
            lock (StratLock) { double v; if (root != null && RootLastEt.TryGetValue(root, out v)) return v; }
            return EtNowSeconds();
        }

        // 0.7.0, the live pieces 4 (ChartBridgeOrders.EngFill, Anthony 2026-12-03): the root's session trades from NinjaTrader's own tick
        // history, from fromEt to toEt (New York wall seconds), as the NQ tick file's final pull asks (1 tick, Last, the trading hours,
        // this contract's own data) through the same gate, off NinjaTrader's thread (one pass on its thread, as BuildTickDay). answer:
        // ({et, price, volume} oldest first, null), or (null, why) when not had now (busy gate, refused, no answer); the caller asks again.
        public static void EngHistoryAsk(string root, double fromEt, double toEt, Action<List<double[]>, string> answer)
        {
            System.Threading.Tasks.Task.Run(() =>
            {
                try
                {
                    Instrument inst = ChartBridgeServer.ServedInstrumentFor(root);
                    if (inst == null || inst.MasterInstrument == null) { answer(null, root + " is not served now"); return; }
                    TimeZoneInfo ntZone = NinjaTrader.Core.Globals.GeneralOptions.TimeZoneInfo;
                    DateTime epoch = new DateTime(1970, 1, 1);
                    DateTime fromUtc = TimeZoneInfo.ConvertTimeToUtc(epoch.AddSeconds(fromEt), ChartBridgeTime.Eastern);
                    DateTime fromNt = TimeZoneInfo.ConvertTimeFromUtc(fromUtc, ntZone), toNt = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow.AddMinutes(ChartBridgeServer.TickToMarginMinutes), ntZone);
                    BarsTicket t = new BarsTicket();
                    string busy = ChartBridgeServer.GateBars("engine bars " + root, inst, fromNt, toNt, ChartBridgeBars.Request1sTimeoutMs, null, t, bars =>
                    {
                        List<double[]> o = new List<double[]>(bars.Count);
                        for (int i = 0; i < bars.Count; i++)
                        {
                            double price = bars.GetClose(i);
                            if (!(price > 0)) continue;
                            double et = ChartBridgeTime.EtSeconds(ChartBridgeTime.ToUtc(bars.GetTime(i)));
                            if (et >= fromEt && et <= toEt) o.Add(new[] { et, price, (double)bars.GetVolume(i) });
                        }
                        return o;
                    });
                    if (busy != null) { answer(null, "the gate is busy: " + busy); return; }
                    System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();
                    long giveUpMs = (long)ChartBridgeBars.QueueWaitMs + ChartBridgeBars.Request1sTimeoutMs + ChartBridgeServer.AnswerCopyMs + 5000;
                    while (!t.Done.Wait(50))
                    {
                        if (!t.Started && sw.ElapsedMilliseconds > ChartBridgeBars.QueueWaitMs && ChartBridgeServer.GateBarsWithdraw(t)) { answer(null, "it waited at the gate"); return; }
                        if (sw.ElapsedMilliseconds > giveUpMs) { answer(null, "no answer from the gate"); return; }
                    }
                    if (t.Error != null) { answer(null, t.Error); return; }
                    List<double[]> got = t.Built as List<double[]>;
                    answer(got, got == null ? "no trades came back" : null);
                }
                catch (Exception ex) { answer(null, ex.Message); }
            });
        }

        // For the agent channel's refusals and /diag: what the backfill is doing for the root (null: nothing).
        internal static string EngFillState(string root) { lock (StratLock) { EngFill f; return EngFills.TryGetValue(root ?? "", out f) ? f.State : null; } }

        // ---------------------------------------------------------- the bar trail's bars (next build)
        // Per root and bar kind (Anthony 2026-11-01: "any bar timeframe"): minute bars of any size that divides the hour, and
        // NinjaTrader's Range bars, built here from the trades ChartBridge sees, with New York wall time (the chart's convention:
        // ChartBridgeTime.EtSeconds, so a daylight saving change or NinjaTrader's own time zone never moves a bar's edges). Tick and
        // volume bars are not offered (Anthony 2026-11-01: not now). A kind's bars are made when an Order Strategy entry with it is
        // placed (BarTrailPlaceProblem; 1 minute bars always) and kept for the run while there is room: at most BarKindsMax kinds a
        // root, and a kind no live entry uses gives its place to a new one. An entry that would need a 17th kind in use at once is
        // refused at placement with the reason (it never fails silently). Only bars known to be whole (minute) or known to be
        // NinjaTrader's own (range) are completed bars; a feed drop starts every kind over.
        //
        // The session (Anthony 2026-11-01: "all trades close by end of day"): the bar trail ends at the session close. At the first
        // trade of a later session on a root (sessions start at 18:00 ET; the CME close is 17:00 ET and nothing trades between), every
        // kind on it starts over with no bar from the session before, and every bar trail entry already filled then is ended: its
        // level is dropped, the bar trail never moves its stop again (the stop stays where it is), and `managed` says so.
        public const int BarKindsMax = 16;   // kinds per root in use at once, at most
        internal class TrailBars
        {
            public readonly string Type;
            public readonly int Size;
            public readonly double Tick;
            // the completed bars the trail may use, oldest first: { the highest price that traded in it, the lowest }, at most BarTrailMax
            public readonly List<double[]> Done = new List<double[]>();
            public long Phantoms;   // range: phantom bars seen and left out (the harness)
            // minute: the close (ms of New York wall time) of the forming bar, its high and low, whether it was joined part way, and
            // whether the next trade is a session's first (its bar is then whole from its start)
            private long cur;
            private double hi, lo;
            private bool partial = true, openNext;
            // range, in whole ticks: the forming bar's edges as NinjaTrader draws them (rh, rl), the prices that actually traded in it
            // (th, tl), whether it is NinjaTrader's own (opened at or after the sync point), and the sync (docs/RANGE_BARS.md
            // "RangeSync", the page's live/bar-builder.js, ported)
            private bool have, exact, synced;
            private long rh, rl, th, tl;
            private long day, syncDay = long.MinValue, sMin, sMax, sPeak, sTrough;
            public TrailBars(string type, int size, double tick) { Type = type; Size = size; Tick = tick > 0 ? tick : 0.25; }

            // Range bars are proven NinjaTrader's own from the sync point on; minute bars need no proof.
            public bool Proven { get { return Type != "range" || synced; } }

            public void Reset() { Done.Clear(); cur = 0; partial = true; openNext = false; have = false; exact = false; synced = false; syncDay = long.MinValue; }

            // The first trade of a new session (d) comes next: nothing from the session before is kept, and the bars start at that
            // trade, whole (minute) and NinjaTrader's own (range: Break at EOD starts a new bar at the session's first trade).
            public void SessionOpen(long d) { Reset(); openNext = true; synced = true; syncDay = d; }

            private void Push(double h, double l) { Done.Add(new double[] { h, l }); if (Done.Count > BarTrailMax) Done.RemoveAt(0); }

            // One trade (et: New York wall seconds). True when it completed at least one bar the trail may use.
            public bool Trade(double et, double price)
            {
                bool done = Type == "range" ? RangeTrade(et, price) : MinuteTrade(et, price);
                openNext = false;
                return done;
            }

            // Minute bars: closed at the bar's end, end-inclusive (a trade at 10:05:00 is in the bar ending 10:05, as NinjaTrader and
            // the minute book). Sizes divide the hour, so the clock's edges are the session's (18:00 ET). A bar closes when the first
            // trade of a later bar arrives; a late trade (an earlier bar) is left out; the first bar after a start or a drop is partial
            // (but not the first bar of a session ChartBridge saw open).
            private bool MinuteTrade(double et, double price)
            {
                long ms = (long)Math.Round(et * 1000), span = Size * 60000L, rem = ms % span, k = rem == 0 ? ms : ms - rem + span;
                if (cur == 0) { cur = k; hi = price; lo = price; partial = !openNext; return false; }
                if (k == cur) { if (price > hi) hi = price; if (price < lo) lo = price; return false; }
                if (k < cur) return false;
                bool whole = !partial;
                if (whole) Push(hi, lo);
                cur = k; hi = price; lo = price; partial = false;
                return whole;
            }

            // NinjaTrader's Range bars (@RangeBarsType.cs OnDataPoint, Break at EOD on: docs/RANGE_BARS.md), in whole ticks, for the
            // bars' edges:
            //  - inside the range (P between high - R and low + R): the bar takes P;
            //  - past the top (P above low + R): NinjaTrader finishes the bar at exactly the range (high = close = low + R, even when
            //    that price did not trade); the next opens one tick above; while P is still more than a range away, phantom bars of
            //    exactly the range fill the gap (each opens one tick past the one before), and the last one holds P and is the forming
            //    bar; past the bottom the same, mirrored;
            //  - the first trade of a new session (18:00 ET) opens a new bar at its price, no phantom fill; the bar before is finished
            //    as it is (it can be short of the range).
            // Anthony 2026-11-01, the stop is never moved to a price that never traded. THE PHANTOM RULE: a phantom bar is a range bar
            // no trade was in. ChartBridge builds the bars itself, trade by trade, so it knows this exactly, never from prices: the
            // bars a single trade makes to fill a jump of more than one range, all but the last one (the one holding that trade), have
            // no trade in them (NinjaTrader gives them volume 0). They are left out of the trail entirely: never counted among the last
            // barTrail bars and their prices never used. And for every bar the trail does use, its high and low are the highest and
            // lowest prices that TRADED in it, not NinjaTrader's drawn edges: a bar a jump finished keeps its traded high (or low),
            // not the untraded edge at exactly the range, and a bar opened a tick past an edge starts from the trade it holds, not
            // from its untraded open.
            // A bar is NinjaTrader's own only from the sync point on (a session's first trade ChartBridge saw, or a swing of more
            // than the range each way: RangeSync); bars before it can have other edges and are never used ("not proven yet").
            private bool RangeTrade(double et, double price)
            {
                long P = (long)Math.Round(price / Tick), R = Size, d = SessionDay(et);
                Sync(d, P);
                if (!have) { have = true; day = d; rh = rl = th = tl = P; exact = synced; return false; }
                bool done = false;
                if (d != day)
                {
                    if (exact) { Push(th * Tick, tl * Tick); done = true; }
                    day = d; rh = rl = th = tl = P; exact = synced;   // synced is true here: the session's first trade syncs
                    return done;
                }
                bool up = P > rl + R, down = P < rh - R;
                if (!up && !down)
                {
                    if (P > rh) rh = P; if (P < rl) rl = P;
                    if (P > th) th = P; if (P < tl) tl = P;
                    return false;
                }
                // the forming bar is finished (NinjaTrader draws it to exactly the range; the trail keeps what traded in it)
                if (exact) { Push(th * Tick, tl * Tick); done = true; }
                long open = up ? rl + R + 1 : rh - R - 1;
                while (true)
                {
                    long end = up ? Math.Min(P, open + R) : Math.Max(P, open - R);
                    if (end == P) { rh = up ? P : open; rl = up ? open : P; th = tl = P; exact = synced; break; }   // the bar holding P
                    Phantoms++;   // a phantom bar: no trade was in it, never used
                    open = up ? end + 1 : end - 1;
                }
                return done;
            }

            // RangeSync, step for every trade in order: true from the trade at which a build from here agrees with NinjaTrader's.
            private void Sync(long d, long P)
            {
                if (synced) return;
                if (syncDay == long.MinValue) { syncDay = d; sMin = sMax = sPeak = sTrough = P; return; }
                if (d != syncDay) { syncDay = d; synced = true; return; }
                long R = Size;
                if ((sPeak - sMin > R && P < sPeak - R) || (sMax - sTrough > R && P > sTrough + R)) { synced = true; return; }
                if (P < sMin) { sMin = P; sPeak = P; } else if (P > sPeak) sPeak = P;
                if (P > sMax) { sMax = P; sTrough = P; } else if (P < sTrough) sTrough = P;
            }
        }

        // The session a New York wall time is in: sessions start at 18:00 ET (the day number of the session's 18:00 start, plus one).
        internal static long SessionDay(double et) { return (long)Math.Floor((et + 86400 - 64800) / 86400); }

        // 1.42: the session of a NinjaTrader time (an execution's Time, in NinjaTrader's time zone), through ChartBridgeTime's
        // ToUtc and EtSeconds as every trade; 0 when it cannot be told.
        private static long SessionOfNt(DateTime nt)
        {
            if (nt <= DateTime.MinValue || nt >= DateTime.MaxValue) return 0;
            try { double et = ChartBridgeTime.EtSeconds(ChartBridgeTime.ToUtc(nt)); return double.IsNaN(et) || !(et > 0) ? 0 : SessionDay(et); }
            catch (Exception) { return 0; }
        }

        // 1.42: the session of an entry's first execution as NinjaTrader lists it (the executions whose Order is the entry or that
        // carry its OrderId, as FillsOf); 0 when none is listed or the list cannot be read. Reads the account's list under its own
        // lock: call without StratLock.
        private static long FillSession(Order entry)
        {
            if (entry == null || entry.Account == null) return 0;
            List<Execution> list;
            try { lock (entry.Account.Executions) list = entry.Account.Executions.ToList(); }
            catch (Exception) { return 0; }
            string id = entry.OrderId;
            long first = 0;
            foreach (Execution x in list)
            {
                if (x == null || !(object.ReferenceEquals(x.Order, entry) || (!string.IsNullOrEmpty(id) && x.OrderId == id))) continue;
                long d = SessionOfNt(x.Time);
                if (d == 0) return 0;   // one it cannot tell: never a guess from the others
                if (first == 0 || d < first) first = d;
            }
            return first;
        }

        // 1.42: every execution ChartBridge delivers (ChartBridgeServer.Deliver: the account's ExecutionUpdate event and its 2 s poll).
        // NinjaTrader may report an entry's fill (OnOrderUpdate, where its legs go and its session is set) before it lists the
        // execution; that entry's session was then the clock's or the latest trade's (SessionGuessed). Its execution now gives the
        // session it filled in, the earlier of this execution's and any listed before it. Only a bar trail entry of this run whose
        // bar trail has not ended: an ended one is never started again, and a session saved before a restart is never changed.
        // account: the execution's account (Deliver's); the entry's own account must be that one too (review LOW 3: never an
        // OrderId alone).
        internal static void StrategyExecution(string account, Order order, string orderId, DateTime time)
        {
            if (managedCount == 0 || string.IsNullOrEmpty(account) || (order == null && string.IsNullOrEmpty(orderId))) return;
            // 0.7.0 (the review, S2): a split's first target's execution time, for its runner's Range trail (FirstOffMoves)
            MEntry first = null;
            lock (StratLock)
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.S != null && m.S.FirstBe && m.S.RangeTrail > 0 && double.IsNaN(m.FirstOffEt) && m.Pairs.Any(p => p.K == 1 && p.Target != null &&
                            (object.ReferenceEquals(p.Target, order) || (!string.IsNullOrEmpty(orderId) && p.Target.OrderId == orderId))))
                        {
                            try { m.FirstOffEt = ChartBridgeTime.EtSeconds(ChartBridgeTime.ToUtc(time)); } catch (Exception) { }
                            foreach (MPair q in m.Pairs) if (q.K == 1 && q.Target != null) m.FirstTargetPx = q.Target.LimitPrice;
                            if (m.FirstOff) first = m;
                            break;
                        }
            if (first != null) FirstOffMoves(first);
            MEntry hit = null;
            lock (StratLock)
                foreach (MEntry m in ManagedByTag.Values)
                    if (m.SessionGuessed && m.Entry != null && m.Account != null && m.Account.Name == account &&
                        (object.ReferenceEquals(m.Entry, order) || (!string.IsNullOrEmpty(orderId) && m.Entry.OrderId == orderId))) { hit = m; break; }
            if (hit == null) return;
            long d = SessionOfNt(time), listed = FillSession(hit.Entry);
            if (d == 0) return;
            if (listed > 0 && listed < d) d = listed;
            bool ended;
            lock (StratLock) ended = ExecSessionLocked(hit, d);
            if (ended) ManagedChanged(hit, true);
        }

        // StratLock held. A guessed session (SessionGuessed) taken from its execution's session d (StrategyExecution, and the fill
        // that read the list again): once only; never for an entry whose bar trail has ended (never started again). An execution
        // of a session before the latest trade seen on root (that session's close has passed) ends its bar trail at once, also
        // when d is the session it was guessed in (review LOW 4). True when a bar trail was ended (the caller tells the pages).
        private static bool ExecSessionLocked(MEntry m, long d)
        {
            if (!m.SessionGuessed || d <= 0) return false;
            m.SessionGuessed = false;
            if (m.BarEnded || m.S == null || m.S.BarTrail <= 0) return false;
            if (m.Session != d) { m.Session = d; saveDirty = true; }
            return SessionPassedLocked(m, d);
        }

        // StratLock held. The one rule for an entry's session d known at its fill or from its execution (the fill, its execution
        // listed or guessed, and ExecSessionLocked): d before the session of the latest trade seen on root means d's close has
        // passed, so the bar trail ends at once (EndBarTrailsLocked) and a stop never moves outside its session. True when a bar
        // trail was ended (the caller saves managed.txt, "barEnded", and tells the pages).
        private static bool SessionPassedLocked(MEntry m, long d)
        {
            long rootNow;
            return d > 0 && m.Root != null && m.Pairs.Count > 0 && RootSession.TryGetValue(m.Root, out rootNow) && d < rootNow && EndBarTrailsLocked(m.Root, rootNow);
        }

        private static readonly Dictionary<string, List<TrailBars>> BarsByRoot = new Dictionary<string, List<TrailBars>>();   // root -> its bar kinds
        private static readonly Dictionary<string, long> RootSession = new Dictionary<string, long>();   // root -> the session of the latest trade seen
        private static readonly Dictionary<string, double> RootLastEt = new Dictionary<string, double>();   // root -> the time (ET seconds) of the latest trade seen
        // Review HIGH 2: root -> a feed drop not yet known to be over (the ET seconds it was marked at: the later of the clock and the
        // last trade seen). Marked by every drop, also one while the market is closed; cleared by a trade of the same session more
        // than BarGapClearSec after it (the feed came back before the close), or used up by the next session's first trade, which
        // then starts the kinds over as after a drop (Reset) instead of as a session ChartBridge saw open (SessionOpen).
        private static readonly Dictionary<string, double> BarGapSince = new Dictionary<string, double>();
        public const double BarGapClearSec = 10;
        // Review LOW 3: the bar kinds placements under way have made (BarTrailPlaceProblem) and their entries do not hold yet: never
        // given to another kind until the placement ends, sent or refused (PlaceOrder calls BarKindsPlaced on its own thread, which
        // lets go of that thread's kinds only). A kind is listed once per placement holding it.
        private static readonly List<string> BarKindsPlacing = new List<string>();
        [ThreadStatic] private static List<string> barKindsMine;
        private static string BarKindKey(string root, string type, int size) { return (root ?? "") + "|" + type + "|" + size.ToString(CultureInfo.InvariantCulture); }

        // The New York wall clock now, in ET seconds (the PC's clock; the harness's simulated NinjaTrader clock when it sets one); NaN
        // when it cannot be read.
        private static double EtNowSeconds()
        {
            try
            {
                Func<DateTime> fake = ChartBridgeServer.ClockForHarness;
                return fake != null ? ChartBridgeTime.EtSeconds(ChartBridgeTime.ToUtc(fake())) : ChartBridgeTime.EtSeconds(DateTime.UtcNow);
            }
            catch (Exception) { return double.NaN; }
        }

        internal static string BarKindText(string type, int size) { return type == "range" ? size + " tick range" : size + " minute"; }

        // StratLock held. Does a live entry on root trail on this kind (one ended at the session close no longer does)?
        private static bool BarKindUsed(string root, string type, int size)
        {
            foreach (MEntry m in ManagedByTag.Values)
                if (m.Root == root && m.S != null && m.S.BarTrail > 0 && !m.BarEnded && m.S.BarType == type && m.S.BarSize == size) return true;
            return BarKindsPlacing.Contains(BarKindKey(root, type, size));   // review LOW 3: held for a placement under way
        }

        // StratLock held. The kind's bars on root, made when asked (tick: the instrument's). With BarKindsMax kinds already, a kind
        // no live entry uses (never 1 minute) gives its place; null only when every one is in use.
        private static TrailBars BarsOf(string root, string type, int size, double tick, bool make)
        {
            List<TrailBars> list;
            if (!BarsByRoot.TryGetValue(root, out list)) { if (!make) return null; list = new List<TrailBars>(); BarsByRoot[root] = list; }
            foreach (TrailBars tb in list) if (tb.Type == type && tb.Size == size) return tb;
            if (!make) return null;
            if (list.Count >= BarKindsMax)
            {
                TrailBars spare = list.FirstOrDefault(x => !(x.Type == "minute" && x.Size == 1) && !BarKindUsed(root, x.Type, x.Size));
                if (spare == null) return null;
                list.Remove(spare);
            }
            TrailBars n = new TrailBars(type, size, tick);
            list.Add(n);
            return n;
        }

        // StratLock held: 1 minute bars on root always (as the first build), and each bar kind a managed entry there trails on
        // (an entry resumed after a restart has no kind made at placement).
        private static void EnsureBars(string root)
        {
            BarsOf(root, "minute", 1, 0.25, true);
            if (managedCount == 0) return;
            foreach (MEntry m in ManagedByTag.Values)
            {
                StratParams s = m.S;
                if (m.Root != root || s == null || s.BarTrail <= 0 || m.BarEnded) continue;
                double tick = m.Instrument != null && m.Instrument.MasterInstrument != null ? m.Instrument.MasterInstrument.TickSize : 0.25;
                BarsOf(root, s.BarType, s.BarSize, tick, true);
            }
        }

        // Placement (PlaceOrderLocked, before anything is sent): the bar kind an entry's bar trail needs is made now, so its bars
        // start with the next trade. Null, or the plain reason it is refused (Anthony 2026-11-01: never silently doing nothing).
        private static string BarTrailPlaceProblem(string root, StratParams s, double tick)
        {
            if (s == null || s.BarTrail <= 0) return null;
            if (s.BarType != "minute" && s.BarType != "range") return "the bar trail's " + s.BarType + " bars are not supported (minute or range bars only)";
            lock (StratLock)
            {
                if (BarsOf(root ?? "", s.BarType, s.BarSize, tick, true) != null) { string k = BarKindKey(root, s.BarType, s.BarSize); BarKindsPlacing.Add(k); (barKindsMine ?? (barKindsMine = new List<string>())).Add(k); return null; }   // review LOW 3: held until the placement ends
                List<TrailBars> list;
                string inUse = BarsByRoot.TryGetValue(root ?? "", out list) ? string.Join(", ", list.Select(x => BarKindText(x.Type, x.Size)).ToArray()) : "";
                return "the bar trail on " + BarKindText(s.BarType, s.BarSize) + " bars cannot run: ChartBridge builds at most " + BarKindsMax +
                       " bar kinds on " + root + " at once and open strategy entries use them all (" + inUse + "); use one of those, or place it once one of those entries is done";
            }
        }

        // Review LOW 3: PlaceOrder, once a placement ends (sent or refused): the kinds this thread's placement held are free again (an
        // entry that was registered holds its kind itself from then on).
        internal static void BarKindsPlaced()
        {
            List<string> mine = barKindsMine;
            if (mine == null || mine.Count == 0) return;
            lock (StratLock) foreach (string k in mine) BarKindsPlacing.Remove(k);
            mine.Clear();
        }

        // StratLock held, at the first trade of a later session on root, and at the first trade seen on root this run (review HIGH 1:
        // ChartBridge may have been stopped across the close): every bar trail entry that filled in a session before d (or in a
        // session not known) is ended (its level dropped; the bar trail never moves its stop again). True when one was ended: the
        // caller saves managed.txt ("barEnded"), so a restart keeps it ended.
        private static bool EndBarTrailsLocked(string root, long d)
        {
            bool any = false;
            foreach (MEntry m in ManagedByTag.Values)
            {
                if (m.Root != root || m.S == null || m.S.BarTrail <= 0 || m.Pairs.Count == 0 || m.BarEnded) continue;
                if (m.Session > 0 && m.Session >= d) continue;   // filled in this session: it trails on
                m.BarEnded = true;
                foreach (MPair p in m.Pairs) p.BarLevel = 0;
                any = true;
            }
            if (any) saveDirty = true;
            return any;
        }

        // StratLock held. The bar trail's state for the pages (`managed` `barTrail`), or null without a bar trail:
        //   on (bars ready), building (fewer whole bars than barTrail yet), notProven (range bars not yet known to be NinjaTrader's
        //   own), ended (the session closed), none (no bars: every kind on the root in use; only after a restart).
        // Cheap (no allocation): it runs on every trade for each bar trail entry on the root. The text follows from the state and
        // the entry's own parameters (BarText), so a change of state is a change of what the pages are told.
        private static string BarStateLocked(MEntry m)
        {
            StratParams s = m.S;
            if (s == null || s.BarTrail <= 0) return null;
            if (m.BarEnded) return "ended";
            TrailBars tb = BarsOf(m.Root ?? "", s.BarType, s.BarSize, 0, false);
            if (tb == null) return "none";
            if (!tb.Proven) return "notProven";
            return tb.Done.Count < s.BarTrail ? "building" : "on";
        }

        private static string BarText(MEntry m, string state)
        {
            StratParams s = m.S;
            if (s == null || state == null || state == "on") return null;
            string kind = BarKindText(s.BarType, s.BarSize);
            if (state == "ended") return "ended at the session close: it no longer moves the stop, which stays where it is";
            if (state == "none") return "not running: no room for " + kind + " bars on " + m.Root + " (at most " + BarKindsMax + " bar kinds at once); the stop stays where it is";
            if (state == "notProven") return "not proven yet: ChartBridge has not seen these " + kind + " bars from the session open (or a swing that proves them NinjaTrader's), so the stop stays where it is";
            return "waiting for " + s.BarTrail + " whole " + kind + " bar" + (s.BarTrail > 1 ? "s" : "");
        }

        // StratLock held: true when the bar trail's state differs from what the pages were last told (and notes it as told).
        private static bool BarStateChangedLocked(MEntry m)
        {
            string st = BarStateLocked(m);
            if (st == null || st == m.BarSaid) return false;
            m.BarSaid = st;
            return true;
        }

        // A feed drop on root (null: every root): every bar kind starts over (no bar forming, the bars before the drop forgotten, a
        // range build unsynced again), so the first bar after the drop is partial (review HIGH). A level a bar close set and not yet
        // sent (BarLevel) is dropped too: the next one comes from whole bars after the drop. The pages are told the new state.
        internal static void BarTrailFeedDropped(string root)
        {
            FeedDroppedThisRun = true;   // the review, R2
            List<MEntry> tell = null;
            double nowEt = EtNowSeconds();
            lock (StratLock)
            {
                // review HIGH 2: the gap is marked on root (null: every root seen), so a session that opens before the feed is known to
                // be back is never taken as seen from its open; a root never seen this run needs no mark (its first trade is not a
                // session open: its first bar is partial and its range bars unproven)
                foreach (string r in (root != null ? new[] { root } : RootSession.Keys.Concat(BarsByRoot.Keys).Distinct().ToArray()))
                {
                    double last, since = double.IsNaN(nowEt) ? double.MaxValue : nowEt;
                    if (RootLastEt.TryGetValue(r, out last) && !(last <= since)) since = last;
                    double was;
                    if (!BarGapSince.TryGetValue(r, out was) || since > was) BarGapSince[r] = since;
                }
                foreach (KeyValuePair<string, List<TrailBars>> kv in BarsByRoot)
                    if (root == null || kv.Key == root) foreach (TrailBars tb in kv.Value) tb.Reset();
                foreach (KeyValuePair<string, EngBars> kv in EngByRoot) if (root == null || kv.Key == root) kv.Value.Reset();   // 0.7.0
                foreach (MEntry m in ManagedByTag.Values)
                {
                    if (root != null && m.Root != root) continue;
                    foreach (MPair p in m.Pairs) p.BarLevel = 0;
                    if (BarStateChangedLocked(m)) { if (tell == null) tell = new List<MEntry>(); tell.Add(m); }
                }
            }
            if (tell != null) foreach (MEntry m in tell) ManagedChanged(m, false);
        }

        // StratLock held, at a bar close of one kind on root: each bar-trail pair on that kind gets its level from the last BarTrail
        // completed bars: below their lowest low (a long) or above their highest high (a short) by BarTrailOffset ticks, on the loose
        // side of the tick grid. Only ever tightens; with fewer bars than BarTrail, nothing yet. With barTrailStart, only once the
        // pair's open profit at the close (its best price since the fill, as trailAfter) has reached it. An entry ended at the session
        // close gets none. MoveDue sends it, under every rule of a move.
        private static void BarClosed(string root, TrailBars tb)
        {
            foreach (MEntry m in ManagedByTag.Values)
            {
                StratParams s = m.S;
                if (m.Root != root || s == null || s.BarTrail <= 0 || m.BarEnded || s.BarType != tb.Type || s.BarSize != tb.Size || m.Pairs.Count == 0 || tb.Done.Count < s.BarTrail || m.Instrument == null) continue;
                double tick = m.Instrument.MasterInstrument.TickSize, hi = double.MinValue, lo = double.MaxValue;
                for (int i = tb.Done.Count - s.BarTrail; i < tb.Done.Count; i++) { hi = Math.Max(hi, tb.Done[i][0]); lo = Math.Min(lo, tb.Done[i][1]); }
                double level = Snap(m.Buy ? lo - s.BarTrailOffset * tick : hi + s.BarTrailOffset * tick, tick, m.Buy);
                foreach (MPair p in m.Pairs)
                {
                    if (s.BarTrailStart > 0 && Math.Round((m.Buy ? p.Best - p.Fill : p.Fill - p.Best) / tick, 6) < s.BarTrailStart) continue;   // not started yet
                    if (p.BarLevel == 0 || Tighter(m.Buy, level, p.BarLevel)) p.BarLevel = level;
                }
            }
        }

        // For the harness and /diag: the completed bars a kind holds on root (default: 1 minute bars).
        internal static int BarTrailBars(string root) { return BarTrailBars(root, "minute", 1); }
        internal static int BarTrailBars(string root, string type, int size)
        {
            lock (StratLock) { TrailBars tb = BarsOf(root ?? "", type, size, 0.25, false); return tb != null ? tb.Done.Count : 0; }
        }
        // For the harness: the completed bars themselves ({ high, low } as traded, oldest first), the phantom bars left out, and
        // the number of bar kinds held on root.
        internal static List<double[]> BarTrailDone(string root, string type, int size)
        {
            lock (StratLock) { TrailBars tb = BarsOf(root ?? "", type, size, 0.25, false); return tb != null ? tb.Done.Select(x => new double[] { x[0], x[1] }).ToList() : new List<double[]>(); }
        }
        internal static long BarTrailPhantoms(string root, string type, int size)
        {
            lock (StratLock) { TrailBars tb = BarsOf(root ?? "", type, size, 0.25, false); return tb != null ? tb.Phantoms : 0; }
        }
        internal static int BarTrailKinds(string root)
        {
            lock (StratLock) { List<TrailBars> list; return BarsByRoot.TryGetValue(root ?? "", out list) ? list.Count : 0; }
        }

        // StratLock held. The level the pair's stop should go to now, or false. PROTOCOL "Breakeven and trailing":
        //   breakeven: once the best price since the fill is beAfter ticks in profit, the stop to fill plus bePlus, once;
        //   trailing: once trailAfter ticks in profit, best minus trailBy, sent only when at least trailStep better than the stop;
        //   with both, the better level wins; never loosens; never at or through the last trade (it waits for the next one);
        //   at most one move per stop per MoveGapMs; one move in flight per stop.
        // 0.7.0, the live pieces 4 (StratLock held; before this trade goes into the pair's best): the engine's own trail rule at
        // this trade (teststudio/engine.py). The Range trail (THE RANGE TRAIL there): armed at the first trade beAfter (in R from
        // the stop's price when the plan names one) in the trade's favour, which moves the stop to the fill (break-even), or, a split's
        // runner, when its first target filled; once armed, each Range bar this trade finished in the trade's direction (its drawn
        // close beyond its drawn open) puts the stop rangeBehind ticks behind its drawn low (a long) or high (a short); the tightest of
        // this trade's levels, only when it is the trade's way from the stop last sent and strictly on the stop's side of this trade.
        // The ATR trail: at the first trade of a later bar (the bar before is complete), the best price since the fill (this trade
        // not yet in it) less atrMult x that bar's ATR (14), to the tick away from the trade, only the trade's way and strictly on
        // the stop's side of that bar's close. A level found here waits in TrailWant for MoveDue (the moves' own rules).
        // 0.9.2: The EMA trail (teststudio/engine.py _trail): at the first trade of a later bar of its size than the fill's trade (the bar
        // before is complete), the stop to that bar's EMA, to the tick away from the trade, only the trade's way (never loosened) and
        // strictly on the stop's side of that bar's close; else it stays.
        private static void TrailDue(MEntry m, MPair p, double price, List<long[]> fin, EngAtr atr) { TrailDue(m, p, price, fin, atr, double.NaN); }
        // 0.9.2: a trail on the engine's own bars (Range 40, ATR, EMA), and the minutes of an ATR or EMA trail's bars
        private static bool EngTrail(StratParams s) { return s.RangeTrail > 0 || s.AtrTrail > 0 || s.EmaTrail > 0; }
        private static int TrailMinutes(StratParams s) { return s.AtrTrail > 0 ? s.AtrTrail : s.EmaTrail; }
        // replayEt (the review, B1): a trade of the rebuild's catch-up at that time (NaN: a live trade). Its Range trail arms only from
        // that trade itself (its price, or a split's first target filled by then), never from where the stop is now.
        private static void TrailDue(MEntry m, MPair p, double price, List<long[]> fin, EngAtr atr, double replayEt)
        {
            bool replay = !double.IsNaN(replayEt);
            StratParams s = m.S;
            Order stop = p.Stop;
            if (s == null || stop == null || p.Halted || !IsWorking(stop.OrderState)) return;
            double tick = m.Instrument.MasterInstrument.TickSize, stopNow = p.Pending != 0 ? p.Pending : stop.StopPrice;
            int sg = m.Buy ? 1 : -1;
            const double eps = 1e-9;
            double cand = 0;
            bool any = false;
            if (s.RangeTrail > 0)
            {
                bool runner = !s.FirstBe || p.K == s.Buckets;
                if (!runner) return;
                bool armed = replay ? p.ReplayArmed : p.RtArmed;
                if (!armed)
                {
                    if (s.FirstBe) armed = replay ? !double.IsNaN(m.FirstOffEt) && AfterFirst(replayEt, price, m.FirstOffEt, m.FirstTargetPx, m.Buy) : m.FirstOff;
                    else if (Math.Round(sg * (price - p.Fill) / tick, 6) >= BeAfterOf(s, p.Fill, m.Buy, tick) || (!replay && sg * (stopNow - p.Fill) >= -eps))
                    {
                        armed = true;
                        cand = Snap(p.Fill, tick, m.Buy); any = true;   // the arm: break-even
                    }
                    if (replay) p.ReplayArmed = armed; else p.RtArmed = armed;
                    if (!armed) return;
                }
                if (fin != null)
                    foreach (long[] b in fin)
                    {
                        int dir = Math.Sign(b[3] - b[0]);
                        if (dir != sg) continue;
                        double at = (sg > 0 ? b[2] - s.RtBehind : b[1] + s.RtBehind) * tick;
                        if (!any || sg * (at - cand) > eps) { cand = at; any = true; }
                    }
                if (any && sg * (cand - stopNow) > eps && sg * (price - cand) > eps && (p.TrailWant == 0 || Tighter(m.Buy, cand, p.TrailWant))) p.TrailWant = cand;
                return;
            }
            if (s.AtrTrail > 0 && atr != null && !double.IsNaN(atr.DoneAtr) && atr.Proven && atr.DoneEnd > p.FillEt * 1000)
            {
                double q = (p.TrailBest - sg * s.AtrMult * atr.DoneAtr) / tick;
                double at = (sg > 0 ? Math.Floor(q + eps) : Math.Ceiling(q - eps)) * tick;
                if (sg * (at - stopNow) > eps && sg * (atr.DoneClose - at) > eps && (p.TrailWant == 0 || Tighter(m.Buy, at, p.TrailWant))) p.TrailWant = at;
            }
            if (s.EmaTrail > 0 && atr != null && atr.Proven && atr.DoneEnd > p.FillEt * 1000)   // 0.9.2
            {
                double e = atr.DoneEma(s.EmaLen);
                if (double.IsNaN(e)) return;
                double at = TickAway(e, m.Buy, tick);
                if (sg * (at - stopNow) > eps && sg * (atr.DoneClose - at) > eps && (p.TrailWant == 0 || Tighter(m.Buy, at, p.TrailWant))) p.TrailWant = at;
            }
        }

        private static bool MoveDue(MEntry m, MPair p, double last, double now, out double level)
        {
            level = 0;
            Order stop = p.Stop;
            if (p.Halted || stop == null || p.Pending != 0 || now - p.LastMoveMs < MoveGapMs) return false;
            OrderState st = stop.OrderState;
            if (!IsWorking(st) || st == OrderState.ChangePending || st == OrderState.ChangeSubmitted || st == OrderState.PartFilled) return false;   // a change already on its way
            double tick = m.Instrument.MasterInstrument.TickSize, stopNow = stop.StopPrice;
            if (!(stopNow > 0)) return false;
            StratParams s = m.S;
            double profit = Math.Round((m.Buy ? p.Best - p.Fill : p.Fill - p.Best) / tick, 6);
            bool have = false;
            if (s.FirstBe && m.FirstOff && p.K != 1 && !p.Be)
            {
                // 0.7.0 (an agent's split): the first target filled: this pair's stop to its own fill price (never loosened, never at or
                // through the last trade: the checks below)
                double be = Snap(p.Fill, tick, m.Buy);
                if (Tighter(m.Buy, be, stopNow)) { level = be; have = true; }
                else p.Be = true;
            }
            if (s.BeAfter > 0 && !p.Be && profit >= BeAfterOf(s, p.Fill, m.Buy, tick))   // 0.7.0: in R from the stop's price when given
            {
                double be = Snap(m.Buy ? p.Fill + s.BePlus * tick : p.Fill - s.BePlus * tick, tick, m.Buy);
                if (Tighter(m.Buy, be, stopNow)) { level = be; have = true; }
                else p.Be = true;   // the stop is already at or past breakeven
            }
            if (s.TrailAfter > 0 && profit >= s.TrailAfter)
            {
                p.Trailing = true;
                double tr = Snap(m.Buy ? p.Best - s.TrailBy * tick : p.Best + s.TrailBy * tick, tick, m.Buy);
                bool step = (m.Buy ? tr - stopNow : stopNow - tr) >= s.TrailStep * tick - 1e-9;
                if (step && Tighter(m.Buy, tr, stopNow) && (!have || Tighter(m.Buy, tr, level))) { level = tr; have = true; }
            }
            // 0.7.0, the live pieces 4: the Range or ATR trail's level due at its trade or bar (TrailDue), sent as soon as the stop moves
            // allow (Anthony 2026-12-03, "Exact, but keep 500 ms": the 500 ms between moves stays, a small live timing difference)
            if (p.TrailWant != 0 && Tighter(m.Buy, p.TrailWant, stopNow) && (!have || Tighter(m.Buy, p.TrailWant, level))) { level = p.TrailWant; have = true; }
            // the bar trail: the level the last bar close set (BarClosed), sent once it is tighter than the stop
            if (s.BarTrail > 0 && p.BarLevel > 0 && Tighter(m.Buy, p.BarLevel, stopNow) && (!have || Tighter(m.Buy, p.BarLevel, level))) { level = p.BarLevel; have = true; }
            if (!have) return false;
            if (m.Buy ? !(level < last - 1e-9) : !(level > last + 1e-9)) return false;   // at or through the last trade: wait
            return Tighter(m.Buy, level, stopNow);   // never loosens
        }

        // A long's stop (a sell stop) is tighter when higher; a short's when lower.
        private static bool Tighter(bool buy, double a, double b) { return buy ? a > b + 1e-9 : a < b - 1e-9; }

        // To the tick grid, on the loose side (a long's stop down, a short's up), never past the level the rule names.
        private static double Snap(double price, double tick, bool buy)
        {
            double k = price / tick;
            return Math.Round((buy ? Math.Floor(k + 1e-6) : Math.Ceiling(k - 1e-6)) * tick, 10);
        }

        // Off NinjaTrader's thread: each move is a change on the working stop at the broker (a stop-limit keeps its offset).
        private static void SendMoves(List<KeyValuePair<MPair, double>> due)
        {
            foreach (KeyValuePair<MPair, double> d in due)
            {
                Order stop = d.Key.Stop;
                try
                {
                    // The account must still be Connected (a change into a dropped connection would only be rejected); the
                    // move is let go, never halted, and a later trade tries again.
                    if (stop.Account == null || StatusOf(stop.Account) != "Connected" || !IsWorking(stop.OrderState))
                    {
                        lock (StratLock) d.Key.Pending = 0;
                        continue;
                    }
                    // Review LOW 4: never a stop move on a position that is not open. The account's position on the contract must be on
                    // the side this stop protects (long for a sell stop, short for a buy stop); flat, the other side, or not readable:
                    // the move is let go (said once per stop), the stop stays where it is, and a later trade tries again.
                    string notOpen = PositionNotOpen(stop);
                    if (notOpen != null)
                    {
                        bool say;
                        lock (StratLock) { d.Key.Pending = 0; say = !d.Key.NotOpenSaid; d.Key.NotOpenSaid = true; }
                        if (say) ChartBridgeServer.Log("strategy stop move not sent: " + stop.Name + " on " + stop.Account.Name + " stays at " + CbJson.Num(stop.StopPrice) + " (" + notOpen + ")");
                        continue;
                    }
                    lock (StratLock) d.Key.NotOpenSaid = false;
                    if (stop.OrderType == OrderType.StopLimit) stop.LimitPriceChanged = Round(stop.LimitPrice + (d.Value - stop.StopPrice), stop.Instrument.MasterInstrument.TickSize);
                    stop.StopPriceChanged = d.Value;
                    stop.Account.Change(new[] { stop });
                    ChartBridgeVoice.OnStopMoved(stop, d.Value);   // 0.6.22: listen only (breakeven, never a trailing move: only at its fill price)
                    ChartBridgeServer.Log("strategy stop move sent: " + stop.Name + " from " + CbJson.Num(stop.StopPrice) + " to " + CbJson.Num(d.Value) + " on " + stop.Account.Name);
                }
                catch (Exception ex) { MoveFailed(stop, d.Value, "the change could not be sent: " + ex.Message); }
            }
        }

        // Review LOW 4: null when the account holds a position on the stop's contract on the side the stop protects; else why not.
        // Read off NinjaTrader's thread with StratLock not held (SendMoves). Every trail (breakeven, the tick trail, the bar trail).
        private static string PositionNotOpen(Order stop)
        {
            int pos;
            try { pos = SignedPosition(stop.Account, stop.Instrument); }
            catch (Exception ex) { return "the position could not be read: " + ex.Message; }
            bool sellStop = stop.OrderAction == OrderAction.Sell || stop.OrderAction == OrderAction.SellShort;
            if (sellStop ? pos > 0 : pos < 0) return null;
            return pos == 0 ? "the position is flat" : "the position is on the other side (" + pos + ")";
        }

        // A move NinjaTrader rejected (or that could not be sent): the stop stays where it was. Fix1 (lead's direction): the first
        // rejection is tried once more, on the next eligible move (the same rules: never loosens, never at or through the last
        // trade, 500 ms apart), with a status warn; a second rejection halts moves for that stop (it stays where it is) with a
        // status warn saying to manage it by hand.
        private static void MoveFailed(Order stop, double to, string why)
        {
            MEntry m = null;
            MPair hit = null;
            bool halted = false;
            lock (StratLock)
                foreach (MEntry x in ManagedByTag.Values)
                    foreach (MPair p in x.Pairs)
                        if (p.Stop == stop) { m = x; hit = p; p.Pending = 0; p.Rejects++; p.Halted = p.Rejects >= 2; halted = p.Halted; }
            if (m == null) return;
            string head = Where(m.Account, m.Instrument) + ": NinjaTrader did not take the move of the strategy stop (bucket " + hit.K + ") to " + Price(to) + " (" + why + "); the stop stays at " + Price(stop.StopPrice);
            if (halted) Warn(head + ". It was refused twice, so breakeven and trailing stop for it: manage it by hand");
            else Warn(head + ". ChartBridge tries once more on the next move");
            ManagedChanged(m, false);
        }

        private static string Price(double p) { return p.ToString("#,0.########", CultureInfo.InvariantCulture); }

        // Every order update on a watched account (OnOrderUpdate, after v2's upkeep): a move confirmed or rejected; a leg or
        // the entry done.
        private static void StrategyOrderUpdate(Order o, OrderEventArgs e)
        {
            MEntry m = ManagedOf(TagOf(o.Name));
            if (m == null) return;
            bool failed = false, changed = false, firstOff = false;
            double pendingTo = 0;
            lock (StratLock)
            {
                foreach (MPair p in m.Pairs)
                {
                    if (p.Target == o && p.K == 1 && m.S != null && m.S.FirstBe && !m.FirstOff && o.OrderState == OrderState.Filled) { m.FirstOff = true; firstOff = true; saveDirty = true; }   // 0.7.0
                    if (p.Stop == o && p.Pending != 0)
                    {
                        if (e.Error != ErrorCode.NoError || o.OrderState == OrderState.Rejected) { failed = true; pendingTo = p.Pending; }
                        else if (Math.Abs(o.StopPrice - p.Pending) < 1e-9 && IsWorking(o.OrderState) && o.OrderState != OrderState.ChangePending && o.OrderState != OrderState.ChangeSubmitted)
                        {
                            p.Pending = 0;
                            NoteFlags(m, p);
                            changed = true;
                        }
                        else if (IsDone(o.OrderState)) p.Pending = 0;   // filled or cancelled meanwhile: nothing to move
                    }
                    if (p.Stop == o || p.Target == o) changed = true;
                }
                if (o == m.Entry) changed = true;
            }
            if (firstOff) FirstOffMoves(m);   // 0.7.0: the move goes out now, from the last trade (a later trade tries again)
            if (failed) { MoveFailed(o, pendingTo, "NinjaTrader: " + (e.Error != ErrorCode.NoError ? e.Error.ToString() : "rejected")); return; }
            // An entry cancelled or rejected with no fill is done at once; the rest waits for the 2 s check (CheckDone).
            if (o == m.Entry && o.Filled == 0 && IsDone(o.OrderState)) { CheckDone(m); SaveManagedSoon(true); return; }
            if (changed) ManagedChanged(m, false);
        }

        // 0.7.0 (firstBe): the first target filled: every other pair's stop due now, by MoveDue's rules against the last trade.
        private static void FirstOffMoves(MEntry m)
        {
            ChartBridgeServer.Log("strategy entry CB#" + m.Tag + ": its first target filled: the other stops go to their fills");
            double last;
            if (m.Root == null || LastPrice(m.Root, out last) != null || !Enabled || !StrategiesOn) return;
            List<KeyValuePair<MPair, double>> due = new List<KeyValuePair<MPair, double>>();
            double now = SNow();
            lock (StratLock)
            {
                if (m.NoMoves || m.Paused) return;
                EngBars eb = null;
                if (m.S != null && m.S.RangeTrail > 0) EngByRoot.TryGetValue(m.Root, out eb);
                // 0.7.0 (the review, S2): the runner's Range trail is armed by this fill; the Range bars finished at or after the first
                // target's execution time count (the engine's rule: by the first's fill trade or later), from the root's recent bars,
                // once; with no execution time yet none (it comes with the execution, StrategyExecution; later bars come with their trades)
                List<long[]> fins = null;
                if (eb != null && m.FirstOff && !double.IsNaN(m.FirstOffEt) && !m.FirstOffBarsDone) { fins = eb.FinSince(m.FirstOffEt, m.FirstTargetPx, m.Buy); m.FirstOffBarsDone = true; }
                foreach (MPair p in m.Pairs)
                {
                    double level;
                    if (m.S != null && m.S.RangeTrail > 0) TrailDue(m, p, last, fins, null);
                    if (MoveDue(m, p, last, now, out level)) { p.Pending = level; p.PendingAt = now; p.LastMoveMs = now; due.Add(new KeyValuePair<MPair, double>(p, level)); }
                }
            }
            if (due.Count == 0) return;
            if (StrategyInline) SendMoves(due);
            else ThreadPool.QueueUserWorkItem(delegate { SendMoves(due); });
        }

        // StratLock held: the flags the page shows, from where the stop is now.
        private static void NoteFlags(MEntry m, MPair p)
        {
            StratParams s = m.S;
            if (s == null || p.Stop == null) return;
            double tick = m.Instrument.MasterInstrument.TickSize, stop = p.Stop.StopPrice;
            if (s.BeAfter > 0 || (s.FirstBe && m.FirstOff && p.K != 1))   // 0.7.0: firstBe's move is a break-even too
            {
                double be = Snap(m.Buy ? p.Fill + s.BePlus * tick : p.Fill - s.BePlus * tick, tick, m.Buy);
                if (!Tighter(m.Buy, be, stop)) p.Be = true;
            }
            if (s.TrailAfter > 0 && Math.Round((m.Buy ? p.Best - p.Fill : p.Fill - p.Best) / tick, 6) >= s.TrailAfter) p.Trailing = true;
            if (s.BarTrail > 0 && p.BarLevel > 0 && !Tighter(m.Buy, p.BarLevel, stop)) p.Trailing = true;   // the stop is at its bar trail level
        }

        // ---------------------------------------------------------- the managed message
        private static string ManagedJson(MEntry m)
        {
            string state, text, name, json, side, barState, barText;
            bool buy;
            List<object[]> rows = new List<object[]>();   // { k, qty, fill, stop order, target order, be, trailing }
            double best = double.NaN;
            Order entry;
            lock (StratLock)
            {
                state = m.State; text = m.Text; buy = m.Buy; entry = m.Entry;
                name = m.S != null ? m.S.Name : null; json = m.S != null ? m.S.Json : null;
                barState = BarStateLocked(m); barText = BarText(m, barState);   // the bar trail's state (null without one), said as it is now
                if (barState != null) m.BarSaid = barState;
                foreach (MPair p in m.Pairs)
                {
                    rows.Add(new object[] { p.K, p.Qty, p.Fill, p.Stop, p.Target, p.Be, p.Trailing });
                    if (double.IsNaN(best) || (buy ? p.Best > best : p.Best < best)) best = p.Best;
                }
            }
            side = buy ? "buy" : "sell";
            StringBuilder b = new StringBuilder("{\"type\":\"managed\",\"id\":").Append(entry != null ? CbJson.Str(IdFor(entry)) : "null")
                .Append(",\"account\":").Append(CbJson.Str(m.Account != null ? m.Account.Name : ""))
                .Append(",\"root\":").Append(CbJson.Str(m.Root ?? ""))
                .Append(",\"side\":").Append(CbJson.Str(side))
                .Append(",\"name\":").Append(CbJson.Str(name))
                .Append(",\"strategy\":").Append(json ?? "null")
                .Append(",\"state\":").Append(CbJson.Str(state))
                .Append(",\"pairs\":[");
            bool first = true;
            foreach (object[] r in rows)
            {
                Order stop = (Order)r[3], target = (Order)r[4];
                bool stopOn = stop != null && IsWorking(stop.OrderState), targetOn = target != null && IsWorking(target.OrderState);
                if (!stopOn && !targetOn) continue;   // a pair that is done is not listed
                int qty = stopOn ? stop.Quantity - stop.Filled : target.Quantity - target.Filled;
                if (!first) b.Append(',');
                first = false;
                b.Append("{\"bucket\":").Append((int)r[0]).Append(",\"qty\":").Append(qty).Append(",\"fill\":").Append(CbJson.Num((double)r[2]))
                 .Append(",\"stopId\":").Append(stopOn ? CbJson.Str(IdFor(stop)) : "null").Append(",\"stop\":").Append(stopOn ? CbJson.Num(stop.StopPrice) : "null")
                 .Append(",\"targetId\":").Append(targetOn ? CbJson.Str(IdFor(target)) : "null").Append(",\"target\":").Append(targetOn ? CbJson.Num(target.LimitPrice) : "null")
                 .Append(",\"be\":").Append((bool)r[5] ? "true" : "false").Append(",\"trailing\":").Append((bool)r[6] ? "true" : "false").Append('}');
            }
            b.Append("],\"best\":").Append(double.IsNaN(best) ? "null" : CbJson.Num(best)).Append(",\"text\":").Append(CbJson.Str(text));
            if (barState != null) b.Append(",\"barTrail\":{\"state\":").Append(CbJson.Str(barState)).Append(",\"text\":").Append(CbJson.Str(barText)).Append('}');   // next build: only with a bar trail
            b.Append('}');
            return b.ToString();
        }

        // Tell the v3 pages (as v2 tells the pages of a tradable account), and save managed.txt when asked.
        private static void ManagedChanged(MEntry m, bool save)
        {
            if (save) SaveManagedSoon(true);
            bool quiet;
            lock (StratLock) quiet = m.Quiet;
            if (quiet) return;
            if (Enabled && m.Account != null && ChartBridgeAccounts.Seen(m.Account.Name)) ChartBridgeV3.SendToV3Traders(ManagedJson(m));   // integration: the shared v3 send; a v3 page sees every watched account
        }

        // After auth: every live managed entry, to a signed-in v3 page.
        private static void SendManagedTo(ChartBridgeClient client)
        {
            if (!client.Trader || !ChartBridgeV3.IsV3(client)) return;   // integration: the one v3 handshake
            List<MEntry> all;
            lock (StratLock) all = ManagedByTag.Values.ToList();
            foreach (MEntry m in all) if (!m.Quiet && m.Account != null && ChartBridgeAccounts.Seen(m.Account.Name)) client.Send(ManagedJson(m));
        }

        // ---------------------------------------------------------- the restart: recover by names and managed.txt
        // Recover (ChartBridgeOrders.cs) hands a strategy entry here. Like Recover, from the order names: the covered contracts
        // and their prices, the working pairs (one per fill mark and bucket). The strategy from managed.txt (RecoverManaged).
        private static Bracket RecoverStrategy(Order entry, out List<Pair> pairs, out bool deferred)
        {
            pairs = new List<Pair>();
            deferred = false;
            string tag = TagOf(entry.Name);
            if (tag == null || entry.Account == null) return null;
            if (!PlansLoaded()) { deferred = true; return null; }   // managed.txt is read with planned_brackets.txt, at start
            Bracket br = new Bracket { Account = entry.Account, Instrument = entry.Instrument, Tag = tag, EntryIsBuy = IsBuy(entry) };
            List<RLeg> legs = LegsOf(entry.Account, tag);
            Dictionary<string, Pair> byKey = new Dictionary<string, Pair>();
            int named = 0;
            foreach (RLeg l in legs)
            {
                string key = l.F + "|" + l.K;
                Pair pair;
                if (!byKey.TryGetValue(key, out pair))
                {
                    byKey[key] = pair = new Pair { Bracket = br, Qty = l.Q };
                    br.Covered = Math.Max(br.Covered, l.F);
                    br.CoveredValue += l.Q * l.P;
                    named += l.Q;
                }
                if (l.Role == "stop") pair.Stop = l.Order; else if (l.Role == "target") pair.Target = l.Order;
            }
            if (br.Covered > named)
            {
                double real = FillValue(FillsOf(entry), 0, br.Covered);   // as v2: from NinjaTrader's executions, never an estimate
                if (!double.IsNaN(real)) br.CoveredValue = real;
                else { br.CoveredValue += (br.Covered - named) * entry.AverageFillPrice; br.ValueEstimated = true; }
            }
            foreach (Pair p in byKey.Values)
                if ((p.Stop != null && !IsDone(p.Stop.OrderState)) || (p.Target != null && !IsDone(p.Target.OrderState))) pairs.Add(p);
            MEntry m = RecoverManaged(tag, entry, entry.Account, entry.Instrument, IsBuy(entry), legs);
            br.StopTicks = m.S != null ? m.S.Stop : 1;   // never "no plan": the fill path always comes to PlaceStrategyLegs
            ChartBridgeServer.Log("strategy entry recovered from the order names " + entry.Name + " (" + br.Covered + " contracts already handled, " + pairs.Count + " working pair(s))");
            return br;
        }

        private class RLeg { public Order Order; public string Role; public int F, Q, K; public double P; }

        // A tag's legs on the account (listed, and just sent), from their names.
        private static List<RLeg> LegsOf(Account a, string tag)
        {
            List<Order> orders;
            lock (a.Orders) orders = a.Orders.ToList();
            lock (Sync) foreach (Order o in Ours) if (o.Account == a && !orders.Contains(o)) orders.Add(o);
            List<RLeg> legs = new List<RLeg>();
            foreach (Order o in orders)
            {
                Match lm = LegNameRx.Match(o.Name ?? "");
                if (!lm.Success || lm.Groups[1].Value != tag) continue;
                legs.Add(new RLeg { Order = o, Role = lm.Groups[2].Value, F = int.Parse(lm.Groups[3].Value, CultureInfo.InvariantCulture),
                                    Q = int.Parse(lm.Groups[4].Value, CultureInfo.InvariantCulture), P = double.Parse(lm.Groups[5].Value, CultureInfo.InvariantCulture),
                                    K = lm.Groups[6].Success ? int.Parse(lm.Groups[6].Value, CultureInfo.InvariantCulture) : 0 });
            }
            return legs;
        }

        // Once per tag: the record, from managed.txt and the legs. Resumed when the line is read and the legs match it (the
        // best price is the larger of the saved one and the trades since the start); else unmanaged: every stop stays where
        // it is, is never moved again, and the pages are told (managed state unmanaged and a status error).
        private static MEntry RecoverManaged(string tag, Order entry, Account account, Instrument inst, bool buy, List<RLeg> legs)
        {
            lock (StratLock)
            {
                MEntry had;
                if (ManagedByTag.TryGetValue(tag, out had)) { if (had.Entry == null && entry != null) had.Entry = entry; return had; }
            }
            ManagedLine line;
            bool readFailed, have;
            lock (StratLock) { readFailed = managedReadFailed; have = ManagedLines.TryGetValue(tag, out line); }
            StratParams s = null;
            string why = null;
            if (readFailed) why = "managed.txt could not be read";
            else if (!have) why = "managed.txt has no line for it";
            else
            {
                string bad = line.Json.Length >= 2 ? ParseStrategy(line.Json.Substring(1, line.Json.Length - 2), out s) : "empty";
                if (bad != null) { s = null; why = "its line in managed.txt could not be read (" + bad + ")"; }
            }
            bool merged = why == null && line != null && line.Merged;   // fix1 (F4): a Merge ran on it: never resumed
            if (merged) why = MergedRestartText;
            // Review HIGH 1: a bar trail entry that filled in an earlier session than now (the saved session), was ended before the
            // restart ("barEnded"), or has fills and no saved session (a line from before this field, or none known): its bar trail
            // stays ended (breakeven and the tick trail resume as before). The safe side: never a bar from a later session.
            double nowEt = EtNowSeconds();
            long nowSession = double.IsNaN(nowEt) ? 0 : SessionDay(nowEt), savedSession = line != null ? line.Session : 0;
            bool filled = entry != null && entry.Filled > 0;
            bool barEnded = s != null && s.BarTrail > 0 && line != null &&
                            (line.BarEnded || (savedSession > 0 ? nowSession == 0 || savedSession < nowSession : filled || legs.Any(l => l.Role != "exit")));
            double tick = inst.MasterInstrument.TickSize;
            if (why == null) why = LegsMismatch(s, buy, legs, tick);
            if (why == null && !StrategiesOn) why = "Order Strategies are off in config.txt (strategies)";
            if (why == null && !Enabled) why = "trading is off in config.txt";
            MEntry m = new MEntry { Tag = tag, Entry = entry, Account = account, Instrument = inst, Buy = buy, Root = ChartBridgeServer.RootFor(inst), S = s, NoMoves = why != null, Merged = merged,
                                    NameStop = entry != null ? NamedStopTicks(entry.Name) : 0,   // fix1 (F5): the stop ticks from the name
                                    BarEnded = barEnded, Session = savedSession };   // review HIGH 1
            double[] hl;
            lock (StratLock) { if (m.Root == null || !SinceStart.TryGetValue(m.Root, out hl)) hl = null; }
            foreach (RLeg l in legs)
            {
                if (l.Role == "exit" || l.Order == null || !IsWorking(l.Order.OrderState)) continue;
                MPair p = m.Pairs.FirstOrDefault(x => x.F == l.F && x.K == l.K);
                if (p == null)
                {
                    double saved;
                    if (line == null || !line.Best.TryGetValue("f" + l.F + "k" + l.K, out saved)) saved = l.P;
                    double fileBest = saved;   // the reviewer's last check: the replay's arm reads managed.txt's best only, never this run's trades before the legs were read back
                    if (hl != null) saved = buy ? Math.Max(saved, hl[0]) : Math.Min(saved, hl[1]);
                    m.Pairs.Add(p = new MPair { K = l.K, F = l.F, Qty = l.Q, Fill = l.P, Best = saved, TrailBest = saved, SavedBest = fileBest, SinceEt = line != null ? ChartBridgeTime.EtSeconds(new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(line.At)) : 0 });   // 0.7.0: the ATR trail's best from the saved best (its fill time is not kept: FillEt 0, EngReplayTrade)
                }
                if (l.Role == "stop") p.Stop = l.Order; else p.Target = l.Order;
            }
            if (s != null && s.FirstBe && legs.Any(l => l.Role == "target" && l.K == 1 && l.Order != null && l.Order.OrderState == OrderState.Filled)) m.FirstOff = true;   // 0.7.0
            foreach (MPair p in m.Pairs) NoteFlags(m, p);
            // Kept even with nothing working: a fill from while ChartBridge was stopped still comes to PlaceStrategyLegs; the
            // 2 second check says done once every fill is handled and no leg works.
            bool open = m.Pairs.Count > 0, waiting = entry != null && IsWorking(entry.OrderState) && entry.Filled == 0;
            m.Quiet = !open && !(entry != null && IsWorking(entry.OrderState));   // a finished entry the names still list: no message unless it fills more
            if (why != null) m.State = "unmanaged";
            else m.State = waiting ? "waiting" : "resumed";
            m.Text = why == null ? (m.State == "resumed" ? "ChartBridge restarted; breakeven and trailing resumed" : null) : why;
            lock (StratLock)
            {
                MEntry had;
                if (ManagedByTag.TryGetValue(tag, out had)) { if (had.Entry == null && entry != null) had.Entry = entry; return had; }   // another thread got there first
                ManagedByTag[tag] = m; managedCount = ManagedByTag.Count;
            }
            string where = Where(account, inst);
            if (!open && !waiting && (entry == null || !IsWorking(entry.OrderState)))
                ChartBridgeServer.Log("strategy entry CB#" + tag + " on " + where + " recovered with no working leg" + (why != null ? " (" + why + ")" : ""));
            else if (why == null) ChartBridgeServer.Log("strategy entry CB#" + tag + " on " + where + ": " + (m.State == "resumed" ? "breakeven and trailing resumed after the restart (" + m.Pairs.Count + " pair(s))" : "waiting for its fill, recovered after the restart"));
            else if (merged) ChartBridgeServer.Log("strategy entry CB#" + tag + " on " + where + ": " + MergedRestartText);   // fix1 (F4): expected, not an alarm
            else if (open)
            {
                List<string> stops = m.Pairs.Where(p => p.Stop != null).Select(p => Price(p.Stop.StopPrice)).Distinct().ToList();
                Alarm(where + ": breakeven and trailing could not be resumed after the restart (" + why + "); " +
                      (stops.Count == 0 ? "there is NO working stop" : stops.Count == 1 ? "the stop stays at " + stops[0] : "the stops stay at " + string.Join(", ", stops)) + ". Manage it by hand");
            }
            else if (s == null && m.NameStop > 0)
                Alarm(where + ": Order Strategy entry CB#" + tag + " could not be resumed after the restart (" + why + "); if it fills, ChartBridge places its stop from the order's name (" +
                      m.NameStop + " ticks from the fill) with NO TARGET and no breakeven or trailing: cancel it and place it again to keep the strategy");   // fix1 (F5)
            else if (s == null)
                Alarm(where + ": Order Strategy entry CB#" + tag + " could not be resumed after the restart (" + why + "); if it fills it gets NO STOP: cancel it and place it again");
            else
                Alarm(where + ": Order Strategy entry CB#" + tag + ": breakeven and trailing could not be resumed after the restart (" + why + "); its fills still get their stop and targets; manage the stop by hand");
            ManagedChanged(m, false);
            return m;
        }

        // The legs must be the strategy's: the closing side, a bucket the strategy has, a target only with targets and at the
        // strategy's distance from its fill, the stop type the strategy says, a working stop on every working pair. Null or why.
        private static string LegsMismatch(StratParams s, bool buy, List<RLeg> legs, double tick)
        {
            int buckets = Math.Max(1, s.Buckets);   // 0.7.0: a bare rest is a bucket
            HashSet<string> stops = new HashSet<string>(), targets = new HashSet<string>();
            foreach (RLeg l in legs)
            {
                if (l.Order == null || !IsWorking(l.Order.OrderState) || l.Role == "exit") continue;
                if (IsBuy(l.Order) == buy) return "a leg is on the entry's side";
                if (l.K < 1 || l.K > buckets) return "leg bucket k" + l.K + " is not in the strategy";
                string key = l.F + "|" + l.K;
                if (l.Role == "stop")
                {
                    stops.Add(key);
                    if ((s.StopLimit >= 0) != (l.Order.OrderType == OrderType.StopLimit)) return "the stop of bucket " + l.K + " is not the strategy's stop type";
                }
                else
                {
                    targets.Add(key);
                    if (s.T.Length == 0) return "a target leg, and the strategy has no target";
                    if (l.K - 1 >= s.T.Length) return "a target leg on the bare rest";   // 0.7.0
                    if (l.K == 1 && (!double.IsNaN(s.FirstMinR) || s.Band > 0)) continue;   // 0.7.0: the nearest level was picked from the levels known at its fill; 0.9.2: the middle band too
                    double want = TargetLevel(s, l.K - 1, l.P, buy, tick);   // 0.7.0: as PlaceStrategyLegs put it
                    if (Math.Abs(l.Order.LimitPrice - want) > 1e-9) return "the target of bucket " + l.K + " is at " + Price(l.Order.LimitPrice) + " and the strategy puts it at " + Price(want);
                }
            }
            foreach (string t in targets) if (!stops.Contains(t)) return "a pair has a working target and no working stop";
            return null;
        }

        // ---------------------------------------------------------- every 2 seconds (CheckLegs, off NinjaTrader's thread)
        // Strategy legs whose entry is not listed (NinjaTrader restarted) are recovered from their names; a working strategy
        // entry not yet known too; a move not confirmed in MoveConfirmMs is let go; a record that is done says so and its line
        // goes; managed.txt is saved when it has changed.
        private static void KeepStrategies(double now)
        {
            if (!PlansLoaded()) return;
            List<Account> accounts = new List<Account>();
            lock (Account.All) foreach (Account a in Account.All) if (!IsNeverTradable(a.Name ?? "")) accounts.Add(a);
            foreach (Account a in accounts)
            {
                if (StatusOf(a) != "Connected") continue;
                List<Order> orders;
                lock (a.Orders) orders = a.Orders.ToList();
                foreach (Order o in orders)
                {
                    string name = o.Name ?? "";
                    bool entry = IsStrategyName(name), leg = !entry && IsStrategyLeg(name);
                    if ((!entry && !leg) || !IsWorking(o.OrderState)) continue;
                    string tag = TagOf(name);
                    if (ManagedOf(tag) != null) continue;
                    try
                    {
                        if (entry) { BracketFor(o); continue; }
                        Order known = orders.FirstOrDefault(x => IsStrategyName(x.Name) && TagOf(x.Name) == tag);
                        if (known != null) { BracketFor(known); continue; }
                        RecoverLegsOnly(a, o.Instrument, tag, !IsBuy(o));
                    }
                    catch (Exception ex) { Alarm(Where(a, o.Instrument) + ": strategy recovery error (" + ex.Message + "); check the stop in NinjaTrader"); }
                }
            }
            List<MEntry> all;
            List<Order> unconfirmed = new List<Order>();
            double sNow = SNow();
            lock (StratLock)
            {
                all = ManagedByTag.Values.ToList();
                foreach (MEntry m in all)
                    foreach (MPair p in m.Pairs)
                        if (p.Pending != 0 && sNow - p.PendingAt > MoveConfirmMs) { p.Pending = 0; NoteFlags(m, p); if (p.Stop != null) unconfirmed.Add(p.Stop); }
            }
            foreach (Order o in unconfirmed) ChartBridgeServer.Log("strategy stop move not confirmed in " + (MoveConfirmMs / 1000) + " s: " + o.Name + " is at " + CbJson.Num(o.StopPrice));
            foreach (MEntry m in all) CheckDone(m);
            lock (StratLock) foreach (string k in RecentlyDone.Where(kv => ChartBridgeTime.NowUtcMs() - kv.Value.Key > RecentlyDoneMs).Select(kv => kv.Key).ToList()) RecentlyDone.Remove(k);   // fix1
            bool dirty;
            lock (StratLock) dirty = saveDirty || saveFailed != null;
            if (dirty) WriteManagedLogged();
        }

        // The legs of a strategy whose entry NinjaTrader no longer lists: the record from the names, the pairs re-linked so a
        // partner still follows.
        private static void RecoverLegsOnly(Account a, Instrument inst, string tag, bool buy)
        {
            List<RLeg> legs = LegsOf(a, tag);
            Dictionary<string, Pair> byKey = new Dictionary<string, Pair>();
            foreach (RLeg l in legs)
            {
                if (l.Role == "exit" || !IsWorking(l.Order.OrderState)) continue;
                Pair pair;
                string key = l.F + "|" + l.K;
                if (!byKey.TryGetValue(key, out pair)) byKey[key] = pair = new Pair { Qty = l.Q };
                if (l.Role == "stop") pair.Stop = l.Order; else pair.Target = l.Order;
            }
            lock (Sync)
                foreach (Pair p in byKey.Values)
                {
                    if (p.Stop != null && !PairOfLeg.ContainsKey(p.Stop)) { IdFor(p.Stop); PairOfLeg[p.Stop] = p; }
                    if (p.Target != null && !PairOfLeg.ContainsKey(p.Target)) { IdFor(p.Target); PairOfLeg[p.Target] = p; }
                }
            RecoverManaged(tag, null, a, inst, buy, legs);
        }

        // Fix1: CheckDone (the 2 s check) and PlaceStrategyLegs (a fill, NinjaTrader's thread) can cross: the entry's last fill is
        // counted as covered just before its legs are placed, and the check can call the record done in between. A record called
        // done in the last minute is kept here, and a fill that finds it gone or done brings it back (state from before, the page
        // told again, its line written again), so its legs and management are never silently dropped.
        private static readonly Dictionary<string, KeyValuePair<double, MEntry>> RecentlyDone = new Dictionary<string, KeyValuePair<double, MEntry>>();
        public const double RecentlyDoneMs = 60000;

        private static MEntry ReviveDone(string tag, string where)
        {
            MEntry m = null;
            lock (StratLock)
            {
                KeyValuePair<double, MEntry> kv;
                if (tag != null && RecentlyDone.TryGetValue(tag, out kv)) { m = kv.Value; ReviveLocked(m); }
            }
            if (m != null) ChartBridgeServer.Log("strategy entry CB#" + tag + " on " + where + ": a fill came as its record was called done; the record is back");
            return m;
        }

        // StratLock held. True when the record had been called done (it is back in ManagedByTag, not announced).
        private static bool ReviveLocked(MEntry m)
        {
            RecentlyDone.Remove(m.Tag);
            if (!m.Announced && ManagedByTag.ContainsKey(m.Tag)) return false;
            m.Announced = false;
            if (m.State == "done") m.State = m.NoMoves ? "unmanaged" : "active";
            ManagedByTag[m.Tag] = m;
            managedCount = ManagedByTag.Count;
            saveDirty = true;
            return true;
        }

        // Done: the entry is done (or not listed) with every fill handled, and no leg works. The page is told once; the line goes.
        private static void CheckDone(MEntry m)
        {
            Order entry;
            bool anyWorking;
            lock (StratLock)
            {
                entry = m.Entry;
                anyWorking = m.Pairs.Any(p => (p.Stop != null && IsWorking(p.Stop.OrderState)) || (p.Target != null && IsWorking(p.Target.OrderState)));
            }
            if (anyWorking) return;
            if (entry != null)
            {
                if (IsWorking(entry.OrderState)) return;
                Bracket br;
                bool uncovered;
                lock (Sync) uncovered = BracketOfEntry.TryGetValue(entry, out br) && br.Covered < entry.Filled;
                if (uncovered) return;   // fills still to get legs
            }
            bool quiet;
            lock (StratLock)
            {
                if (m.Announced) return;
                m.Announced = true;
                quiet = m.Quiet;
                m.State = "done";
                ManagedByTag.Remove(m.Tag);
                ManagedLines.Remove(m.Tag);
                RecentlyDone[m.Tag] = new KeyValuePair<double, MEntry>(ChartBridgeTime.NowUtcMs(), m);   // fix1: a fill racing this check revives it
                managedCount = ManagedByTag.Count;
                saveDirty = true;
            }
            if (!quiet && Enabled && m.Account != null && ChartBridgeAccounts.Seen(m.Account.Name)) ChartBridgeV3.SendToV3Traders(ManagedJson(m));   // integration: the shared v3 send
        }

        // ---------------------------------------------------------- managed.txt
        // One line per managed entry: "<tag>\t<strategy as the flat JSON object sent>\t<best price per pair>\t<saved UTC ms>",
        // the best prices as "f2k1:24995.25,f2k2:24995.25" ("-" for none). Written whole through a temp file, off NinjaTrader's
        // thread (at placement, at each fill, at most once a second as the best price moves, and every 2 s while it has
        // changed or a write failed). Read once at start with planned_brackets.txt (LoadPlans, a pool thread). A file that
        // exists but cannot be read is never rewritten that run. Lines older than 7 days are dropped when read.
        private class ManagedLine { public string Json; public Dictionary<string, double> Best = new Dictionary<string, double>(); public double At; public bool Merged; public long Session; public bool BarEnded; }
        // Fix1 (F4): a fifth field "merged" marks an entry a Merge swap ran on (a line without it is read as before).
        // Review HIGH 1 (1.41.0 / 0.6.11): then, each optional and in this order, "session:<day>" (the session the entry first filled
        // in, SessionDay) and "barEnded" (its bar trail ended at a session close). A line without them is read as before; a bar trail
        // entry with fills and no session is recovered with its bar trail ended (the safe side).
        private const string MergedRestartText = "merged before the restart: breakeven and trailing stay off for this position, every stop stays where it is (manage it by hand)";
        private static readonly Dictionary<string, ManagedLine> ManagedLines = new Dictionary<string, ManagedLine>();   // lines read and not yet recovered
        private static bool managedReadFailed, saveDirty;
        private static string saveFailed;
        private static double lastSaveMs;
        private static int saveQueued;
        private static readonly object ManagedFileLock = new object();
        public static Func<string> ManagedReadFault, ManagedWriteFault;   // test hooks (unused in NinjaTrader)
        private static readonly Regex ManagedLineRx = new Regex("^([0-9a-f]{8})\t(\\{[^\t]*\\})\t([^\t]*)\t([0-9]{1,15})(\tmerged){0,1}(\tsession:[0-9]{1,9}){0,1}(\tbarEnded){0,1}$");   // fix1 (F4): optional "merged"; review HIGH 1: optional "session:<day>", "barEnded"

        private static string ManagedFile { get { return Path.Combine(ChartBridgeConfig.Folder, "managed.txt"); } }

        private static void ClearStrategies()
        {
            lock (StratLock) { ManagedByTag.Clear(); ManagedLines.Clear(); SinceStart.Clear(); BarsByRoot.Clear(); RootSession.Clear(); RootLastEt.Clear(); BarGapSince.Clear(); EngByRoot.Clear(); EngFills.Clear(); EngTold.Clear(); EngRootIs.Clear(); FeedDroppedThisRun = false; BarKindsPlacing.Clear(); RecentlyDone.Clear(); managedCount = 0; managedReadFailed = false; saveDirty = false; saveFailed = null; lastSaveMs = 0; }
        }

        // LoadPlans (a pool thread, at start, before plansLoaded is set): read the lines into memory.
        private static void LoadManaged(int gen)
        {
            Dictionary<string, ManagedLine> read = new Dictionary<string, ManagedLine>();
            string failed = null;
            int bad = 0;
            double now = ChartBridgeTime.NowUtcMs();
            for (int attempt = 1; attempt <= PlanReadTries; attempt++)
            {
                read.Clear(); bad = 0; failed = null;
                try
                {
                    string fault = ManagedReadFault != null ? ManagedReadFault() : null;
                    if (fault != null) throw new IOException(fault);
                    lock (ManagedFileLock)
                        if (File.Exists(ManagedFile))
                            foreach (string raw in File.ReadAllLines(ManagedFile))
                            {
                                string text = raw.TrimEnd('\r', '\n');
                                if (text.Trim().Length == 0) continue;
                                Match m = ManagedLineRx.Match(text);
                                if (!m.Success) { bad++; continue; }
                                double at = double.Parse(m.Groups[4].Value, CultureInfo.InvariantCulture);
                                if (now - at > PlanKeepMs) continue;
                                ManagedLine line = new ManagedLine { Json = m.Groups[2].Value, At = at, Merged = m.Groups[5].Success, BarEnded = m.Groups[7].Success,
                                                                     Session = m.Groups[6].Success ? long.Parse(m.Groups[6].Value.Substring(9), CultureInfo.InvariantCulture) : 0 };
                                if (m.Groups[3].Value != "-")
                                    foreach (string part in m.Groups[3].Value.Split(','))
                                    {
                                        string[] kv = part.Split(':');
                                        double px;
                                        if (kv.Length == 2 && Regex.IsMatch(kv[0], "^f[0-9]{1,6}k[1-3]$") && double.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out px)) line.Best[kv[0]] = px;
                                    }
                                read[m.Groups[1].Value] = line;
                            }
                    break;
                }
                catch (Exception ex) { failed = ex.Message; }
                if (attempt < PlanReadTries) Thread.Sleep(PlanReadRetryMs);
            }
            int cur;
            lock (PlanMemLock) cur = planGeneration;
            if (cur != gen) return;   // a load from before a Clear() never lands in the next run
            lock (StratLock)
            {
                managedReadFailed = failed != null;
                foreach (KeyValuePair<string, ManagedLine> kv in read) if (!ManagedLines.ContainsKey(kv.Key)) ManagedLines[kv.Key] = kv.Value;
            }
            if (failed != null)
                Alarm("managed.txt could not be read (" + failed + "); Order Strategy positions from before this start keep their stops where they are (no breakeven or trailing); manage them by hand. " +
                      "Order Strategies are off for this run: new strategy entries are refused; fix the file and restart");   // fix1 (F5)
            if (bad > 0) ChartBridgeServer.Log("skipped " + bad + " unreadable line(s) in managed.txt");
        }

        // Ask for a save: now (placement, a fill), or as the best price moves (at most once a second; the 2 s check does
        // the rest). Always off NinjaTrader's thread.
        private static void SaveManagedSoon(bool now)
        {
            bool go;
            lock (StratLock) { saveDirty = true; go = now || ChartBridgeTime.NowUtcMs() - lastSaveMs >= 1000; }
            if (!go) return;
            if (StrategyInline) { WriteManagedLogged(); return; }
            if (Interlocked.CompareExchange(ref saveQueued, 1, 0) != 0) return;   // one queued write takes the latest state
            ThreadPool.QueueUserWorkItem(delegate
            {
                try { Interlocked.Exchange(ref saveQueued, 0); WriteManagedLogged(); }
                catch (Exception ex) { ChartBridgeServer.Log("managed.txt error: " + ex.Message); }
            });
        }

        // The harness: write managed.txt now, on the calling thread.
        public static void SaveManagedNow() { WriteManagedLogged(); }

        private static void WriteManagedLogged()
        {
            string was, err = WriteManaged();
            lock (StratLock) { was = saveFailed; saveFailed = err; }
            if (err != null && was == null)
                Alarm("managed.txt could not be saved (" + err + "); breakeven and trailing may not survive a restart; ChartBridge tries again every 2 seconds and says so when it is saved");
            else if (err == null && was != null) Warn("managed.txt is saved again (it failed before: " + was + ")");
        }

        // Writes the records (and lines read but not yet recovered) as they are now, tried a few times. Null, or why not.
        private static string WriteManaged()
        {
            string err = null;
            for (int attempt = 1; attempt <= PlanWriteTries; attempt++)
            {
                err = WriteManagedOnce();
                if (err == null || err == ManagedNotRead) break;
                if (attempt < PlanWriteTries) Thread.Sleep(PlanWriteRetryMs * attempt);
            }
            return err == ManagedNotRead ? null : err;
        }

        private const string ManagedNotRead = "managed.txt not read yet";

        // Review HIGH 1: the optional session fields of a managed.txt line ("" for neither). 1.42: only for an entry whose strategy has
        // a bar trail (nothing else reads them), so a rollback to a ChartBridge before 0.6.11, which skips a line with them as
        // unreadable, recovers only bar trail entries as unmanaged; every other entry's line reads there as before.
        private static string SessionFields(bool barTrail, long session, bool barEnded)
        {
            if (!barTrail) return "";
            return (session > 0 ? "\tsession:" + session.ToString(CultureInfo.InvariantCulture) : "") + (barEnded ? "\tbarEnded" : "");
        }

        // 1.42: a line read and not yet recovered: does its strategy have a bar trail? (Unreadable: no; such a line's entry is never
        // resumed, and its session fields are kept only for a bar trail.)
        private static bool LineHasBarTrail(ManagedLine l)
        {
            StratParams s;
            try { return l.Json != null && l.Json.Length >= 2 && ParseStrategy(l.Json.Substring(1, l.Json.Length - 2), out s) == null && s != null && s.BarTrail > 0; }
            catch (Exception) { return false; }
        }

        private static string WriteManagedOnce()
        {
            lock (ManagedFileLock)
            {
                List<string> lines = new List<string>();
                if (!PlansLoaded()) return ManagedNotRead;   // never overwrite the file before it has been read
                lock (StratLock)
                {
                    if (managedReadFailed) { saveDirty = false; return ManagedNotRead; }   // could not be read at start: never rewritten this run (said at start)
                    double now = ChartBridgeTime.NowUtcMs();
                    foreach (MEntry m in ManagedByTag.Values)
                    {
                        if (m.S == null) continue;
                        string best = string.Join(",", m.Pairs.Select(p => "f" + p.F + "k" + p.K + ":" + p.Best.ToString("R", CultureInfo.InvariantCulture)));
                        lines.Add(m.Tag + "\t" + m.S.Json + "\t" + (best.Length > 0 ? best : "-") + "\t" + ((long)now).ToString(CultureInfo.InvariantCulture) + (m.Merged ? "\tmerged" : "") + SessionFields(m.S.BarTrail > 0, m.Session, m.BarEnded));
                    }
                    foreach (KeyValuePair<string, ManagedLine> kv in ManagedLines)
                        if (!ManagedByTag.ContainsKey(kv.Key))
                        {
                            string best = string.Join(",", kv.Value.Best.Select(b => b.Key + ":" + b.Value.ToString("R", CultureInfo.InvariantCulture)));
                            lines.Add(kv.Key + "\t" + kv.Value.Json + "\t" + (best.Length > 0 ? best : "-") + "\t" + ((long)kv.Value.At).ToString(CultureInfo.InvariantCulture) + (kv.Value.Merged ? "\tmerged" : "") + SessionFields(LineHasBarTrail(kv.Value), kv.Value.Session, kv.Value.BarEnded));
                        }
                    saveDirty = false;
                    lastSaveMs = now;
                }
                try
                {
                    string fault = ManagedWriteFault != null ? ManagedWriteFault() : null;
                    if (fault != null) throw new IOException(fault);
                    Directory.CreateDirectory(ChartBridgeConfig.Folder);
                    ChartBridgeFiles.WriteLines(ManagedFile, lines.ToArray());   // 0.6.3 (audit C3): write-through, flushed, the previous copy kept as .bak
                    return null;
                }
                catch (Exception ex) { lock (StratLock) saveDirty = true; return ex.Message; }
            }
        }
    }
}
