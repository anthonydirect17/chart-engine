# chart-engine

Anthony's trading chart. A Canvas 2D candlestick engine built to feel as smooth as OpenMarket:

- wheel and pinch zoom that eases in and stays anchored under the pointer;
- a price axis that re-fits smoothly instead of snapping;
- a live candle that grows toward each tick, with a flashing price tag and a bar-close countdown;
- throw-to-pan, live-edge following and a "Jump to live" icon at the top of the price scale;
- levels, session VWAP, trade marks and volume;
- a Colors panel so the candles can be any colors you like.

It has no dependencies, draws only when something changes, and runs at 60 fps in about half a
millisecond a frame. It is the chart for the trading app and the standard for every chart in every
project (see [CHART_STYLE.md](CHART_STYLE.md)).

**Live demo:** https://anthonydirect17.github.io/chart-engine/ (sample MNQ data and a simulated feed;
not market data). It updates on every push to `main`. To run it offline, open `index.html` in a browser.

## Live trading chart (NinjaTrader 8)

`live/` is the chart fed by real market data through **ChartBridge**, a NinjaTrader 8 add-on in `nt8/`.
It is **read only** unless trading is turned on in ChartBridge (see [Trading from the chart](#trading-from-the-chart)).
The page needs ChartBridge 0.5.2 or newer (chart 1.21.0, `live/COMPAT.json`): the PC updater installs it only on a PC that
runs one, so a PC on an older ChartBridge keeps the page it has.

1. From this folder on the Windows PC: `powershell -ExecutionPolicy Bypass -File nt8\install.ps1`
2. NinjaTrader > New > NinjaScript Editor > compile (F5). Check New > NinjaScript Output for
   `ChartBridge: serving http://localhost:8765/`.
3. Open `http://localhost:8765/` in Chrome or Edge. The first time on each PC it asks Anthony to **set a
   4-digit PIN** (see [The PIN on ChartBridge's page](#the-pin-on-chartbridges-page)).

`http://localhost:8765/` is the **workspace** (1.12.0): panels on a 12 x 6 grid, one browser window per screen, each
window with its own layout (`?layout=Main`, `?layout=Second`). Charts with slim headers (instrument and bars, the
Indicators menu, drawing tools), Time and Sales, and the **order ticket** (see [The workspace's order
ticket](#the-workspaces-order-ticket)). Each instrument's trades come in once per window, whatever the number of panels
showing it. Colors sit in the top bar, everything general (Glide, Range style, hotkeys, large prints, the PIN) in
Settings. The top bar also has **Flatten all** and **KEYS ON / OFF**. The workspace is ChartBridge's only page since
1.22.0: the **single chart page** is gone (Anthony 2026-10-10; it is kept on the branch
`archive/chart-single-page-2026-10-10`). `/single.html` is now a small stub, installed by `install.ps1` and the PC updater
over the old page, that opens the workspace, so a bookmark to it still works.

**The display round (1.14.0, Anthony's list):** nothing scrolls (every menu, popover and dialog fits at 1366x768 and up;
Colors and Settings in two columns, an indicator's gear beside the list); panels resize from any edge or corner;
Time and Sales colors each trade by where it printed against the quote (ChartBridge 0.3.8's `q`: above the ask, at it,
between, at the bid, below it; editable in the tape's gear; by side with an older ChartBridge), big trades (the bubbles'
floors) bold and brighter; grid lines off by default (Settings); 80 px of room right of the last bar at any zoom
(Settings); working orders, bracket legs and planned stop and target lines always on the price scale; the VWAP no longer
sizes the chart (off the scale it gets an edge marker); the legend shows the time left in the bar (Range: ticks left),
ATR(14) and the change from the prior settlement (ChartBridge 0.3.7; blank with none). Bubbles are sized by the order
(area by size over the floor), placed on the bar their prints traded in, and say their size in the legend on hover; the price scale keeps the legend clear. Batch 2: the profile's colors in its gear (brighter rows), the IB folded into
Levels with PD VAH, PD VAL and a drawn PD POC, each level its own toggle, the developing POC, VAH and VAL, up to 10 chips,
the VWAP from 09:30 ET (RTH only) or 18:00 ET per chart, a short header on small panels, and an **Aa** header text toggle
per chart. The single chart page (gone in 1.22.0) had the
workspace's cleanup (one toolbar line, 2-letter chips, the drawing tools and Reset view in a small menu, Glide, Range
style, grid, room and the PIN in Settings). "chart x.y.z · ChartBridge a.b.c" is in the LIVE badge's tooltip and in
Settings. The page's clock follows Windows clock fixes (re-anchored to the PC's clock every 5 s, as ChartBridge does).

**1.15.0 (the workspace; `/single.html` stays as 1.14.0):** **4h, 1D and 1W** charts of NinjaTrader's own bars (ChartBridge
0.3.7 `htf`, kept live by `htfBar` and the trades; with an older ChartBridge the choices say they need 0.3.7), VWAP and
levels on 4h, none on 1D and 1W (a note says so); **1 hour charts load 30 days** of 1-minute history (15 minute 10);
a **middle-click ring** on any chart's plot (Trend line, Price line, Clear this chart, and the new **Zone**, a shaded box
between two prices and two times; Shift and Ctrl clicks still place orders while a tool is armed); a quiet **corner
readout** on every chart (the bar countdown and the ATR), shown on small panels and with the header text off; Room right
80, 120 or 160 px (120 by default); **compact order labels** ("TGT 1", "STP 1", "L1 +4.50 +$90", the full label on
hover, the hit areas and the x as before); a note when a press on an order does nothing ("Armed is off: arm to move or
cancel orders", or "Armed went off: ChartBridge reconnected"); and two new panels: the **Account panel** (today's open,
realized and day P&L and trades, then Positions with Close, Orders with x, and Fills with each flat-to-flat trade's P&L)
and the **Quote board** (NQ and ES: last, change and % from the prior settlement, the session's high and low).

**1.16.0 (the display round; `/single.html` keeps its 1.14.0 legend):** **no text inside a workspace chart** (no legend,
no **Aa** toggle); a small badge in each chart's header says **ARMED** while its orders are live and the connection when
it is not LIVE; a **stale feed** (no trade for 10 s in RTH, 09:30 to 16:00 ET, or 60 s outside it, while CME Globex is
open) draws a thin amber edge on the chart and "Feed stale 12 s" in its badge, gone with the next trade; the size of the
**bubble under the mouse** joins the corner readout ("Buy 142 · Bar 0:54 · ATR(14) 5.58"); the **auto-fit keeps every
bubble in view inside the plot**; a new panel, the **Data Box** (the bar under the cursor on any chart, else the newest
bar of the last chart hovered: open time and how long it lasted, OHLC, range, volume, buy and sell volume, delta, the
largest print and the bubbles; the tape timing, ChartBridge's receipt of a trade to the frame that drew it); **maximize
and restore** a panel (the square beside its x, or a Maximize panel hotkey set in Settings, never a trading key); a
**laptop preset** (two blank layout tabs, Main and Second, tight margins); **New layout** starts with no panels; **IBM
Plex served from the PC** (`live/fonts`, SIL OFL): the pages load nothing from the internet; and the shared feed keeps a
rolling window of live trades, so a panel added late in a long day loads on its own and no other panel reloads.
With ChartBridge 0.4.0 the **Quote board** adds the quote-only markets (YM, RTY, GC, SI, CL, 6E, ZN, ZB) in compact rows
after NQ and ES, the bonds in NinjaTrader's 32nds (ZB 118'15, ZN 104'035) (each board's ⋯ menu hides the markets you
uncheck, on that board only, saved with the layout), and a new panel, the **Account page**, lists
every account ChartBridge watches: Accounts (connection, balance, today's P&L, position, the room to the trailing
drawdown and the daily loss limit, amber at 70 percent used and red at 90, also on the charts trading that account; the
trading checkmark, the Gone list and Archive), Positions, Working orders, Today's trades (gross and net), the Copier and
a Log. Every control on it shows while its switch is on (all on by default since 2026-10-07; an off line in `config.txt`
turns one off); details in
`nt8/PROTOCOL.md`, "The page's Account page". Each workspace window opens **one** v3 connection to ChartBridge 0.4.0,
shared by the Account page, the order ticket's 0.4.0 parts and the Bot tab; the order ticket's own connection stays as
in 0.3.8 and carries every order (`nt8/PROTOCOL.md`, "The page's v3 connection"). With an older ChartBridge nothing new
is opened or sent.

Live CME data is licensed for your own screen: never publish it (the GitHub Pages demo stays on sample
data).

On the page, the **Indicators** menu (1.6.0) adds, shows, hides and removes Volume bars, VWAP, Levels, Fills, the
**Initial balance** (today's 1-hour IB, 1.5.3; part of Levels since 1.14.0, each level line its own switch), the **Volume profile** and the **Cumulative delta** pane (1.7.0: market
buys minus market sells below the chart, counted from when the page opens or the trades' sides were measured, and from
0 again at 18:00 ET; the sides from ChartBridge 0.3.4) per chart pane, with a search box ("/" opens it), a Recent line, Hide
all and Restore, and a pin for each on the chip strip beside the button (1.14.0: a click opens the indicator's settings with an on/off switch at the top; at most 10, the rest behind +N when they do not fit). **Chart
signals** (1.12.1, Anthony's NinjaScript indicators, counted from the page's opening from the trades' sides): **Absorption
bars** (Signals group, no chip; a large trade, a volume spike and a rejection close on one bar paint it cyan or yellow at
the close, an outline while it forms; settings per instrument and bar type in its gear), **Large-order bubbles** (Volume
group; same side prints within 100 ms from the large-print floor, the workspace's Time and Sales floors) and the delta
pane's **divergence arrows** (its gear, Show divergences). Hiding
Fills never hides the open trade (its entry fills, the position line, working orders, stop and target lines). One
**Account** picker, the order bar's (or, with no order bar, a compact one in the toolbar), chooses the account for
orders and whose fills are marked. **Range** bars are
built like NinjaTrader's (every finished bar exactly the range; see `docs/RANGE_BARS.md`), or from traded
prices only, picked next to the range size, which is kept per instrument. Every choice is remembered in
this browser as soon as it is made. The same chart can be mounted in another page (The Desk) with
`ChartLive.mount`, read only; see `live/EMBED.md`. `http://localhost:8765/diag` shows what ChartBridge
sees (accounts, fill counts, clock, The Desk queue, since 0.3.3 where each load's backfill met the live
trades, since 0.3.4 how each trade's side, buy or sell, was found, and since 0.3.5 each instrument's session table and
served window); see `nt8/PROTOCOL.md`.

**Light Range chart, exact profile** (chart 1.8.0 with ChartBridge 0.3.5): a Range or seconds chart opens with the last
2 hours of trades (`rangeHours`), which ChartBridge asks NinjaTrader for once per session and keeps in memory, so a reload
or a second page starts from the same trade without asking NinjaTrader again. Range bars are drawn only from the first
bar proven to be NinjaTrader's own (a session start, or a swing of more than the range each way; `docs/RANGE_BARS.md`),
never offset bars before it, and once drawn they stay all day. The volume profile comes from ChartBridge's table of the
session's volume at each price, fed by the live trades, on every view: exact from 18:00 ET. When ChartBridge starts
after 18:00 it loads the session once, at start, one instrument at a time (`profileRoots`), and the profile says "Volume
profile building, from HH:MM ET" until then. A NinjaScript compile (F5) restarts ChartBridge, so a compile during the
session counts as such a start: the session is loaded once more. The Range and seconds windows and these session loads go
to NinjaTrader one at a time; a minute chart's last-trades request (as in 0.3.3) is not queued behind them. If NinjaTrader
never answers one of them (or answers at the time limit but its copy does not finish within 30 s more), ChartBridge
asks for no more tick history (no window, no session load, no minute chart's last
trades) until NinjaTrader answers it or restarts: meanwhile Range and seconds charts open from ChartBridge's memory or start
from live trades, and say why. Orders and Flatten work during any load. With ChartBridge 0.3.4 or older the chart loads as before.

Settings live in `Documents\NinjaTrader 8\ChartBridge\config.txt` (optional, one `key = value` per
line; recompile or restart NinjaTrader after a change):

| Key | Default | What it does |
|---|---|---|
| `port` | `8765` | Web port (this PC only). |
| `roots` | `MNQ, NQ, MES, ES` | Instruments offered. |
| `quoteRoots` | `YM, RTY, GC, SI, CL, 6E, ZN, ZB` | ChartBridge 0.4.0: markets served for the Quote board only, each on its own front-month roll (NinjaTrader's rollover list when it covers today). Every order for them is refused. A root in both lists is quote only; `quoteRoots =` for none. See `nt8/PROTOCOL.md`, 0.4.0 hardening and markets. |
| `contract.MNQ` | front month by the CME roll rule | Force a contract, e.g. `MNQ 12-26`. |
| `days`, `tickHours` | `5`, `8` | 1-minute history days; tick backfill cap for seconds and range bars. |
| `rangeHours` | `2` | 0.3.5: the hours of recent trades a Range or seconds chart opens with (1 to 8). |
| `profileRoots` | `MNQ, NQ, ES, MES` | 0.3.5: when ChartBridge starts after 18:00 ET, the instruments whose session so far is loaded once, one at a time in this order, for an exact volume profile. Others count from the live trades ("since HH:MM ET"). |
| `postFills` | `false` | `true` also sends every fill to The Desk (see `nt8/PROTOCOL.md`). |
| `deskUrl` | `http://localhost:8800` | Where The Desk runs. |
| `bars` | off | `on` sends each session's 1-minute bars to The Desk after the close (ChartBridge 0.3.6, see below). |
| `barsRoots` | `NQ, MNQ, ES, MES` | Whose bars `bars = on` sends. |
| `pc` | the Windows computer name | This PC's name in the bars messages, e.g. `HOME` or `WORK`. |
| `trading` | `false` | `true` turns on order entry from the chart (see below). |
| `tradeAccounts` | none | Exact account names, e.g. `Sim101, <eval name>`, no wildcard; Backtest and Playback never. With `accountChecks` on (the default) they only come pre-checked on the first start (no `accounts.txt` yet); with `accountChecks = off` they are the accounts the chart may trade. |
| `maxQty.MNQ` | `1` | Position cap per instrument root, one line per root (`maxQty.NQ = 1`, ...). ChartBridge 0.5.3 (Anthony, 2026-10-10): agents never read `maxQty.MNQ`; an agent's MNQ entries may be up to 20 (its own rule and the hard ceiling still apply). The line, or 1 with no line, caps the page, the bot and the copier. |
| `maxTicksAway` | none | ChartBridge 0.3.7: a limit or stop price at most this many ticks from the last price (none: no limit; before 0.3.7 always 200). A value that is not a whole number of 1 or more means no limit, said in the Output window and to the signed-in pages. |
| `maxBracketTicks` | none | ChartBridge 0.3.7: a bracket at most this many ticks (0.3.8: a market or resting entry's stop and target ticks, and a `plan`'s). None: no limit. Same rule for a mistyped value. |
| `allowOrigins` | none | Other web pages that may open the read-only WebSocket (ChartBridge 0.3.1), comma separated, each an exact `scheme://host[:port]`, no wildcard, e.g. `https://desk.example.com, http://100.64.0.10:8800` for The Desk's Live trading page (add `http://localhost:8800` or `http://127.0.0.1:8800` too if The Desk is ever opened that way). One line: the last `allowOrigins` line wins. Non-ASCII host names in punycode. They can read, never trade. |
| `accountChecks` | on | ChartBridge 0.4.0 (on with no line; `accountChecks = off` turns it off, Anthony 2026-10-07): each account's trading checkmark on the page's Accounts tab is gate 2 in place of `tradeAccounts` (saved by ChartBridge in `accounts.txt`; on the first start the `tradeAccounts` names come pre-checked). `trading = true` stays the master switch. |
| `orderTypes` | on | 0.4.0: stop-limit and MIT orders (`orderTypes = off` turns them off). |
| `strategies` | on | 0.4.0: Order Strategies with an entry: stop, up to 3 targets, breakeven, trailing (`strategies = off` turns them off). |
| `merge` | on | 0.4.0: Merge, one stop and one target set for the whole position at the first leg's prices (`merge = off` turns it off). |
| `cancelFromList` | on | 0.4.0: the Working orders tab cancels an order on any watched account (`cancelFromList = off` turns it off). |
| `copier` | on | 0.4.0: the copier engine; followers may be Sim or real accounts, each through every account gate, marked SIM or LIVE on the page (`copier = off` turns it off). |
| `bot` | on | 0.4.0: the bot channel (`/bot`, its own secret in `bot-secret.txt`); auto and accepted proposals trade the account chosen on the Bot tab (Sim101 until you choose another, kept in `bot-account.txt`), Sim or LIVE, marked plainly (`bot = off` turns it off). |
| `botRoot` | `MNQ` | 0.4.0: the one root the bot may trade (1 contract). |
| `botLibrary` | `bot-library.json` | 0.4.0: the file `GET /bot-library` serves to ChartBridge's own page (next to `config.txt`, or a full path; `.json`, at most 2 MB). |
| `timeServer` | `time.windows.com` | ChartBridge 0.5.6: the time server this PC's clock is checked against every 5 minutes (SNTP, UDP port 123, 2 s at most, on ChartBridge's own thread), so the page can split its feed delay into the PC clock's part and the real delay ("feed 2435 ms = clock +2310 ms, real 125 ms") and warn "PC clock off by N s" from 0.5 s. It only measures: it never sets the clock or changes a setting. `timeServer = off` turns the check off (the feed shows as before). See `nt8/PROTOCOL.md`, Delay readout. |
| any other key | | Does nothing. ChartBridge 0.5.5 says so once in the Output window each time it reads `config.txt`: "config.txt: `<key>` is not a ChartBridge setting; the line does nothing". The retired `accounts` (0.5.1) and `quoteHours` (0.3.7) lines are such keys; they can go. A `maxQty.<ROOT>` line whose value is not a whole number is said the same way (the cap stays 1). |

**This PC only** (ChartBridge 0.3.1). Windows' web server (HTTP.sys) listens on every network interface and
matches only the `Host` header, so the `localhost` address alone does not keep other devices out. ChartBridge
therefore refuses (403) every request that does not come from this PC, on every path, before anything else,
and takes a browser WebSocket only from its own page or an `allowOrigins` entry. A local program that sends no
`Origin` header (such as The Desk's server relay) is allowed. As a second layer, keep inbound port 8765 blocked
in the Windows firewall; in an admin PowerShell:

```
New-NetFirewallRule -DisplayName "ChartBridge 8765 block inbound" -Direction Inbound -Protocol TCP -LocalPort 8765 -Action Block
```

The firewall does not filter traffic within the PC, so the chart and The Desk on this PC keep working. After
installing 0.3.1, check once that a plain request and a WebSocket upgrade to the PC's Tailscale or LAN address
get 403 (the two `curl` lines are in "Network access" in `nt8/PROTOCOL.md`).

**Never forward anything to 8765**: no cloudflared ingress, `tailscale serve` or `funnel`, `netsh interface
portproxy`, `ssh -R` or local reverse proxy pointing at it. A forwarded client arrives as 127.0.0.1 and passes the
this-PC rule. The rules keep out other devices and web pages, not software running on this PC: any local program
can connect from 127.0.0.1 and send any `Origin`.

### The PIN on ChartBridge's page

ChartBridge 0.3.2 locks its own page (`http://localhost:8765/`) with a 4-digit PIN, so someone else at this PC
cannot open it and see or trade Anthony's accounts. It is a kid lock, not high security, and it never locks
Anthony out of a trade:

- **Setting it.** While no PIN is set, the page shows **Set a PIN** (enter four digits, then the same four
  again). Nothing streams and no order bar shows until then. Each PC has its own PIN, set on that PC.
- **Unlocking.** Each time the page opens (or is reloaded) it asks for the PIN, with a pad that works with
  the mouse, touch or the keyboard (digits, Backspace, Delete clears). A wrong PIN is simply refused:
  **there is no lockout**, nothing is counted and nothing waits, so the right PIN always works at once.
- **Staying unlocked.** Once unlocked, the page stays unlocked while it is open, including across a
  ChartBridge restart (a recompile with F5, or restarting NinjaTrader): the page reconnects on its own and
  signs in again without asking. The unlock lives only in the open page (never saved in the browser), so
  a reload asks again. Armed is still off after a reload or a dropped connection, as before.
- **Changing it.** The **PIN** button in the toolbar asks for the current PIN, then the new one twice.
  Pages already open stay unlocked.
- **Forgotten PIN.** Delete `pin.txt` in `Documents\NinjaTrader 8\ChartBridge\` on this PC (NinjaTrader
  may stay open; no recompile). The page then asks for a new PIN the next time it opens or reconnects. Only
  someone at this PC can do this. Pages that were open keep their current connection, but once they
  reconnect they ask for the new PIN like any other page.
- **First run.** On a fresh PC, whoever opens the page first sets the PIN: open it and set the PIN right
  after installing.
- **Revoking.** Deleting `pin.txt` also revokes every open page: each asks for the new PIN on its next
  reconnect.
- **A damaged or locked pin.txt** (a backup or antivirus holding it, a power cut mid-write) never counts as
  "no PIN": open pages keep working from the copy ChartBridge read earlier, nobody is offered "Set a PIN",
  and the page recovers by itself once the file reads again. If ChartBridge starts with it damaged, the page
  keeps its unlock and waits, with a note saying why; delete `pin.txt` if it stays that way.
- **What is stored.** `pin.txt` holds a salted PBKDF2-SHA256 hash of the PIN (50,000 iterations), never
  the PIN, plus a random key that lets ChartBridge recognise pages it has unlocked. ChartBridge never logs
  the PIN or any token; `/diag` shows only whether a PIN is set.
- **What it does not touch.** The Desk's Live tab (listed in `allowOrigins`, with its own PIN) and local
  programs such as The Desk's relay connect exactly as before, without ChartBridge's PIN. The chart mounted
  in The Desk (`ChartLive.mount`) never shows the PIN pad.

Details: "PIN" in `nt8/PROTOCOL.md`.

### Daily bars to The Desk (`bars = on`, ChartBridge 0.3.6, off by default)

The Desk tags each trade with the levels around it, and for that it needs the day's 1-minute bars. With
`bars = on` in `config.txt`, ChartBridge sends them from NinjaTrader's own data:

- **What:** every finished 1-minute bar (open, high, low, close, volume, exactly as NinjaTrader has them) of
  the session, 18:00 to 17:00 New York time (the Sunday evening counts as Monday), for NQ, MNQ, ES and MES.
  One message per contract per session: the front month the chart uses, plus any other contract of that
  root you had fills in that session. Each bar carries its start time. Nothing else: no account, no PIN,
  no token, only the market data and this PC's name (`pc`).
- **When:** a few minutes after the 17:00 close, if NinjaTrader is connected; and when ChartBridge starts
  (about 2 minutes after, once the charts have loaded), any of the last 5 sessions The Desk has not taken
  yet, so the first run also sends the day before. Weekends and full holidays are skipped. Nothing during
  regular trading hours (09:30 to 16:15 ET) except that catch-up at the start.
- **Never in the way:** each request goes to NinjaTrader through the same one-at-a-time gate as the Range
  windows and session backfills (0.3.5), last of all, and only when nothing of the chart's is out, queued,
  still to come or loading; it never starts beside one, and never touches order entry. A bars request
  NinjaTrader does not answer in 60 s is given up and the chart's requests go on (the chart never waits on bars;
  one may then go while NinjaTrader is still working on it). A request that fails is
  logged and tried again 15 minutes later, 3 times at most, then not until the next start.
- **Like fills:** each message waits in `pending_bars.jsonl` (next to `pending_fills.jsonl`) until The
  Desk takes it (`POST /api/bars` at `deskUrl`, retried every 10 seconds), so a restart or The Desk being
  closed loses nothing. A message The Desk calls malformed is set aside in `rejected_bars.jsonl` and, since 0.3.7,
  listed in `refused_bars.txt`, so it is not asked for again after a restart either; a waiting message more than
  40 days old is dropped. Sessions The Desk took are listed in `sent_bars.txt`. `/diag` shows a `bars` section: on or off, the last session
  sent per contract, how many wait, what it waits for at the gate, and the last problem. Details: "Daily bars to The Desk" in
  `nt8/PROTOCOL.md`.

### Settlement, 4h, 1D and 1W bars, and the weekly profile (ChartBridge 0.3.7, data side)

For the page's day % change, its 4h, 1D and 1W charts and the weekly profile, ChartBridge sends the prior session's
settlement from NinjaTrader with the date it settles (in `hello` and when it changes, including the 18:00 roll; null when
it has no reliably dated value; kept in `settlements.txt` with its contract across restarts, so a restart on a roll day
never takes the old contract's value), answers a page's `htf` request with
NinjaTrader's own 240-minute, day or week bars (asked once per instrument and timeframe through the gate, last, never
beside a chart load; a request NinjaTrader does not answer in 15 s is given up with the reason and asked again no sooner
than 60 s later, so the chart never waits on it; kept in memory for other pages and reloads; the forming bar follows the
live trades), and answers
`weekProfile` with the last 5 sessions' volume at price from its session tables (never a NinjaTrader request; a missing
session is said). Old pages ignore all of it. Details: "Settlement, higher-timeframe bars and the weekly profile" in
`nt8/PROTOCOL.md`.

Without NinjaTrader, `npm run bridge` starts a fake bridge with sample data at `http://localhost:8765/live/` (the
workspace)
(`npm run bridge -- --trading --trade-accounts=Sim101,DEMO-EVAL --max-qty=MNQ:5` to try order entry on
simulated fills; the flags are listed at the top of `test/fake-bridge.mjs`). The fake has the same PIN; it
asks for one to be set unless started with `--test-pin=<made-up PIN>`, and `--pin-file=<path>` keeps it
across fake restarts.

### Keep this PC up to date

`nt8\update-pc.ps1` keeps the chart page on each trading PC (HOME, the laptop, WORK) up to date by itself, and copies a
new ChartBridge into NinjaTrader by itself when that is safe; Anthony presses F5. Windows PowerShell and git only; no admin, no Python, no token of
its own (once the repo is private it reads CI with this PC's chart-engine token, the one git fetch uses: below).

- **The page updates by itself.** The updater checks when you sign in and twice a day, at 9:00 AM and 5:00 PM New York
  time (Anthony, 2026-10-23: every updater checks twice a day and at sign-in). It installs the newest commit on `main` whose CI is green: `unit` on both ubuntu-latest and
  windows-latest (today's workflow), or `unit-windows` on HOMESERVER's runner (after the move below), and only when that page works with the ChartBridge compiled on this PC (`live/COMPAT.json`). An open
  page keeps running what it loaded, so an open trade is never disturbed.
- **ChartBridge copies itself; F5 is Anthony's one hand step** (chart 1.64.0, ChartBridge 0.6.27; Anthony 2026-11-29:
  "I am okay with the F5 being the only part that is not automated"). A new one is fetched and staged, and the scheduled
  check copies it into `bin\Custom\AddOns` by itself, through the same all-or-nothing copy as `-InstallChartBridge` (the
  files it replaces kept first, for `rollback-chartbridge`), only when it can tell all of these, and otherwise waits for its
  next check, saying why: every account is flat with no working order, and no bot is armed (ChartBridge's own `/diag`
  `copyGate`: every connected account flat, the personal bot and every agent in Shadow; and no account that was connected
  earlier in this NinjaTrader session and is not connected now, read from `/diag`'s `accounts` list, whatever positions or
  orders NinjaTrader last showed for it; an account never connected in this NinjaTrader session never holds the copy,
  ticked or not (2026-12-04, WORK's 100 old accounts: ChartBridge has placed and follows nothing on it in this session),
  so `copyGate`'s `notKnown` alone no longer holds it), and the NinjaScript Editor is closed (an open editor compiles as soon as a file changes),
  read twice: ChartBridge's own window list inside NinjaTrader (`copyGate` `editor`, read only for `/diag?copyGate=1`), and no window of NinjaTrader titled
  NinjaScript Editor read from outside. After a `rollback-chartbridge`, that version and older wait for a hand
  `-InstallChartBridge` (a hold that cannot be read holds every version). It asks again
  just before the first file is replaced. Anything it cannot read is "could not tell", and could not tell always waits.
  It never compiles: the page then says **ChartBridge x.y.z copied: press F5 in NinjaTrader when flat** until the
  compiled version is the new one. A ChartBridge older than 0.6.27 cannot answer the gate, so the first one, 0.6.27,
  goes in by hand once (`-InstallChartBridge`, below), as before. `status` and `check` print what the gate says now, and
  beside it the NinjaScript Editor's state (open, closed or unknown, chart 1.65.0), whatever the accounts answer.
- **Your clone is never moved.** The updater only fetches `main` and stages what it needs under `updater\staged\`; it
  never checks out, pulls or merges. Pull the clone yourself when you want to (that changes nothing the task runs).
- **The task runs its own copy** of the updater, `updater\bin\update-pc.ps1`: always the file of a commit on `main`
  whose CI is green, checked byte for byte against that commit. It changes only when you run `register` again or
  `-InstallChartBridge` (never to an older one), and every run checks it is still the file that was pinned (if not, it
  does nothing and says so in the log). A new commit on `main` never changes it by itself. After setup, run everyday
  commands with that copy too (below), so they are the same code the task runs.
- **A cut-off install repairs itself.** If the PC loses power or sleeps while page files are being replaced, the next
  run finishes the install (or goes back to the previous page) before anything else, even when paused.
- State and log: `Documents\NinjaTrader 8\ChartBridge\updater\` (`update.log`, `status.json`, `state.json`, the staged
  files, the previous page, `bin\`). `config.txt` and the PIN file are never touched.

**One-time setup.** Open Windows PowerShell (not as administrator), with NinjaTrader running and ChartBridge compiled.
Paste each block in turn; each ends in **OK** (go on) or **STOP** (read the line, fix it, paste the block again).

1. The clone, on `main`, up to date. This block never switches branches: if the clone is on another branch or has
   changes, it stops and says so.

   ```powershell
   $ce = @("$env:USERPROFILE\chart-engine", 'C:\TheDesk\chart-engine') | Where-Object { Test-Path (Join-Path $_ '.git') } | Select-Object -First 1
   if (-not $ce) { 'STOP: no chart-engine clone at %USERPROFILE%\chart-engine or C:\TheDesk\chart-engine' } else {
     Set-Location $ce; $br = git symbolic-ref --short HEAD; $dirty = git status --porcelain --untracked-files=no
     if ($br -ne 'main') { "STOP: the clone is on '$br', not main. When the work there is saved: git checkout main, then paste this block again" }
     elseif ($dirty) { 'STOP: the clone has changed files (git status shows them). Commit or put them aside, then paste this block again' }
     else { git pull --ff-only; if ($LASTEXITCODE -ne 0) { 'STOP: git pull failed (see the lines above)' }
       elseif ((git symbolic-ref --short HEAD) -eq 'main' -and (Test-Path .\nt8\update-pc.ps1)) { "OK: $ce is on main, up to date" }
       else { 'STOP: the clone is not on main with nt8\update-pc.ps1' } } }
   ```

2. What this PC has now. It asks ChartBridge's `/diag` for the version compiled here and saves what /diag reports
   (in `updater\state.json`, so a page waiting for F5 follows on the next check); it never writes a page or
   ChartBridge file:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\nt8\update-pc.ps1 status
   ```

   STOP "page folder is missing": this PC never had ChartBridge. While flat, with the NinjaScript Editor closed, run
   `powershell -NoProfile -ExecutionPolicy Bypass -File .\nt8\update-pc.ps1 -InstallChartBridge` (it asks first),
   open the NinjaScript Editor and press F5, then paste block 2 again. STOP "version is not known": start NinjaTrader
   (ChartBridge compiled), then paste block 2 again.

3. A dry run (fetches `main`, asks GitHub for CI, changes nothing):

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\nt8\update-pc.ps1 check
   ```

4. The first update, by hand:

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\nt8\update-pc.ps1 update
   ```

5. The scheduled task for this Windows user. It checks when you sign in and twice a day, at 9:00 AM and 5:00 PM New
   York time: one daily trigger for each (`-DailyAt 08:30` for one other New York time, `-DailyAt 08:30,16:00` for
   another pair). It prints those times on this PC's clock. A check only installs page files (an open page keeps what
   it loaded and shows "Update ready: reload when flat") and never ChartBridge, so a check changes nothing that is open
   while you trade. If the PC is off or asleep at a check's time, that check is skipped rather than run at a random
   later hour; the next sign-in or the next daily check runs. The two checks never run an update at the same moment:
   the task never starts twice at once, and each run holds `updater.lock`. Every check of the task's own works out
   the New York times again and moves the daily checks if this PC's clock drifted from them (a trip to another time
   zone, or DST dates that differ from New York's); the log says so. An `update` you run from the clone's copy
   changes no trigger and says so; the pinned copy (`$u` below) run by hand counts as the task's own check when the
   window is not elevated and you are the task's user.
   Register pins the updater from the newest green commit on `main` (it fetches first); it refuses a file changed by
   hand or from a branch, and never goes back to an older updater than the one pinned. Run it from a normal
   PowerShell window, not as administrator: the task's own run may not be allowed to move the daily check of a task
   registered from an elevated window (register warns, and `status` shows when a move failed).

   ```powershell
   powershell -NoProfile -ExecutionPolicy Bypass -File .\nt8\update-pc.ps1 register
   ```

   To check the daily times are kept on this PC's clock (times with no ending such as `-04:00` or `Z`, for example
   `2026-09-30T09:00:00` and `2026-09-30T17:00:00`): `(Get-ScheduledTask 'ChartEngine Updater').Triggers | Select StartBoundary`.
   `status` prints each daily time, its time on this PC's clock and its next run.

   The task starts hidden (Anthony, 2026-10-22: every scheduled program runs hidden). Register writes a one-line
   launcher, `updater\bin\update-pc.hidden.vbs`, and the task runs `wscript.exe //B` on it (batch mode: no WScript
   error dialog); the launcher runs the same Windows PowerShell command with no window and waits for it, so the task
   shows Running and its Last Result as before. `status` says `task start: hidden`, prints the command the task runs,
   and ends with STOP when the launcher is missing or changed. Register again keeps the clone the task runs (`-Repo`),
   read from the task or its launcher; it refuses another clone unless `-Repo` is given.

   A task registered before the hidden start (it starts `powershell.exe`, a console may flash, and checks at 5:05 PM)
   moves to the launcher at an `-InstallChartBridge` run by a copy of the updater that has this change, for example
   from an up to date clone (`git pull --ff-only` first), or at once with `update-pc.ps1 register`. It prints what it
   kept, and the daily checks become 9:00 AM and 5:00 PM unless you had set another time. Run from a pinned copy
   older than this change, `-InstallChartBridge` only pins the new copy, and the move then happens at the next
   install. It is refused, and says why, from an elevated window or as another user. Until it moves, each check
   writes one WARN line in update.log saying so.

   A task behind a hand-made launcher in `C:\SchwabDesk_bulk\hidden` (WORK and HOME made theirs on 2026-10-22, with
   `cmd /s /c "cd /d ... && powershell ..."` in it) is read the same way, and the task's own automatic check moves it
   to its own launcher by itself, with 9:00 AM and 5:00 PM and sign-in, once a pinned copy that has this change runs it
   (so after the next `-InstallChartBridge` or `register`; `-InstallChartBridge` itself moves it at once when run from
   an up to date clone). It keeps `-Repo`, leaves the hand-made `.vbs` on disk, and is refused (one WARN line in
   update.log naming why, nothing changed) when elevated, as another user, for a task that does not run only while
   signed in (logon type other than Interactive), or when the task's command carries anything but `update -Repo`.

   A task already on the hidden launcher with the 9:00 AM check alone (registered before 2026-10-23's second check)
   gets the 5:00 PM one by itself: the first automatic check run by a pinned copy that has this change adds the
   trigger to the task, and changes nothing else (not the action, the launcher or the pinned copy). The pinned copy
   changes only at `-InstallChartBridge` or `register`, so a PC picks it up after its next one of those. Only the
   task's own run adds it (the task starts through its own launcher, which runs the pinned copy, and this run is that
   copy; not elevated; the task's own user); anything else is said in update.log and in `status`, and `register`
   adds it at once. A time you set by hand (`-DailyAt 08:30`) stays one check.

**Everyday commands, with the task's own copy.** Paste this once per PowerShell window, then use `$u` as below:

```powershell
$u = Join-Path ([Environment]::GetFolderPath('MyDocuments')) 'NinjaTrader 8\ChartBridge\updater\bin\update-pc.ps1'
if (Test-Path $u) { "OK: $u" } else { 'STOP: no pinned copy yet: do setup block 5 (register) first' }
```

For example `powershell -NoProfile -ExecutionPolicy Bypass -File $u status`. It knows the clone from its pinned.json.

**What the notices mean.** On the chart page's status line, at the bottom (never over the order bar or the chart, and
it never moves them; it never reloads anything):

- **Update ready: reload when flat**: new page files are installed. Reload the page when flat to use them.
- **ChartBridge x.y.z waits to copy itself: not flat** (or: a bot is armed; close the NinjaScript Editor; held after a
  rollback; could not tell): a new ChartBridge is staged, and the last check did not copy it, for that reason. It copies
  itself at the next check (sign-in, 9:00 AM or 5:00 PM) once every answer is yes. `status` says the reason in full.
  A Windows notification says once that it is ready, and so do `update.log` and `status.json`.
- **ChartBridge x.y.z ready to install (flat, then F5)**: a new ChartBridge is staged by an updater that does not copy
  it by itself (older than chart 1.64.0), or a check that did not reach the copy. Anthony installs it (below).
- **ChartBridge x.y.z copied: press F5 in NinjaTrader when flat**: it was copied (by itself or by hand); it runs after F5
  in the NinjaScript Editor. The note goes as soon as the ChartBridge the page is connected to says it is x.y.z or newer
  (1.16.0). A Windows notification says the same once when it copied itself.
- **Page files are being updated: do not reload yet**: files are being replaced right now (a few seconds).
- **Page update cut off: run update-pc.ps1 status**: an install was cut off (a power loss, a closed lid). Do not
  reload. The next check repairs it by itself; when flat you can run `repair` (page files only, never ChartBridge).
- **DO NOT press F5: ChartBridge files are mixed. Run update-pc.ps1 status and report**: `-InstallChartBridge`
  failed half way (a file held by the NinjaScript Editor, antivirus or OneDrive, or a power loss) and the old files
  could not all be put back, so `bin\Custom\AddOns` holds new and old ChartBridge files. Do not compile. `status`
  says which files changed and where the old ones are kept; the notice goes once AddOns holds one whole set again
  (the old files put back, or `-InstallChartBridge` run again with nothing holding the files).
- **Updater stopped: run update-pc.ps1 status**: the task's copy of the updater failed its own check (changed, or its
  `pinned.json` is gone), so the scheduled check does nothing. Run `register` again from the clone.

On a narrow window the notice is shortened ("Update ready"); hovering it shows the whole text.

**Install a new ChartBridge by hand** (while flat in every account, with the NinjaScript Editor closed: an open editor
compiles as soon as a file changes). The scheduled check does this by itself when it can tell it is safe (above); by hand
it is the first 0.6.27, a version held after a rollback, or now rather than at the next check:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $u -InstallChartBridge
```

To move a task registered before the hidden start to the launcher in the same step, run it from an up to date clone
instead of `$u` (`git -C <clone> pull --ff-only`, then `-File <clone>\nt8\update-pc.ps1 -InstallChartBridge`): a
pinned copy older than that change only pins the new copy, and the task then moves at the next install.

It installs from `updater\staged\` (the green commit that was announced), never from the clone. It shows the staged
version and the one compiled here, asks once (type `y`), then writes the add-on files next to the old ones and replaces
them back to back (the files it replaces are kept in `updater\previous-addons\`). All or nothing: if one file cannot
be replaced (the NinjaScript Editor, antivirus or OneDrive holds it), every file already replaced is put back and it
says nothing changed; close what holds the file and run it again. If the put-back fails too, it says **DO NOT press
F5** (above). Then it says: open the NinjaScript
Editor and press **F5** while flat, then open `http://localhost:8765/diag` and check `"version"` shows the new one (or
run `update-pc.ps1 status`), then reload the chart page. A page that needs the new ChartBridge waits until /diag shows
it: after F5, run `update` (or `status`, which notes the new version for the next check). A page that works with both
installs at once; if it cannot be written right then, the ChartBridge part still counts and the page follows on the
next update. `-InstallChartBridge` also moves the task's copy of the updater to that commit (never to an older one).

**Put the last ChartBridge back** (release 1; while flat in every account, with the NinjaScript Editor closed), when a new
ChartBridge misbehaves after its F5:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File $u rollback-chartbridge -Flat
```

It copies the files the last `-InstallChartBridge` replaced (kept in `updater\previous-addons\`) back over AddOns, through
the same all-or-nothing copy, then says to press **F5** while flat and check `/diag`. `-Flat` is your word that you are flat:
the updater cannot check NinjaTrader's positions while NinjaTrader is closed, so without it nothing is done; then it asks
once (type `y`). Each install records the set it kept and every file's sha256 in `updater\state.json`; the command refuses,
saying why, when that record is missing (a set kept by an older updater), the set is gone or incomplete, a file does not
match its sha256, AddOns changed since that install, or the kept set is the same as AddOns (an install run twice keeps the
earlier set). The files it replaces are kept first, so running it again goes forward again. It never changes the page
(`rollback` does that). The version it went back from (and anything older) never copies itself again; a newer one on
`main` does, and `-InstallChartBridge` by hand ends the hold.

**Pause, roll back, and the rest:**

| Command (`powershell -NoProfile -ExecutionPolicy Bypass -File $u ...`) | What it does |
| --- | --- |
| `status` | what is installed and waiting, and why; it saves what /diag reports (the version compiled here) in `updater\state.json`, and never writes a page or ChartBridge file. It also reads the task as Task Scheduler keeps it: a Disabled task, or a last run that broke (its LastTaskResult), ends in STOP, and a task whose state folder is not this window's has its own last run shown |
| `check` | dry run: what `update` would do now |
| `update` | the automatic path, by hand |
| `rollback` | puts the previous page files back; that commit is skipped until a newer one is on `main`. `rollback` again goes forward again |
| `rollback-chartbridge -Flat` | puts the ChartBridge files the last `-InstallChartBridge` replaced back (above), then F5 while flat; again goes forward again |
| `repair` | page files only, never ChartBridge: finishes or undoes a cut-off install, or writes a whole page (staged, previous, or the clone's page files; the clone's only when its `live/COMPAT.json` allows the ChartBridge compiled here, or it says plainly that it could not check) |
| `pause` / `resume` | turns the automatic update off and on (off is never the default; a cut-off install is still repaired while paused) |
| `register` / `unregister` | the scheduled task "ChartEngine Updater" for this Windows user: at sign-in and daily at 9:00 AM and 5:00 PM New York time (`-DailyAt`), started hidden (wscript.exe //B and a one-line launcher) |

Why it waits (all in `update.log`): CI not finished or red; GitHub not reachable (without a login it reads CI with
no token: 60 requests an hour per address, and a pass uses two); the repo private and this PC with no chart-engine
token (below); ChartBridge's version not known (NinjaTrader closed and nothing recorded yet); the page needs a newer
ChartBridge; paused; or a commit rolled back by hand.

**Going private (Anthony 2026-11-04).** chart-engine becomes a private repo, and its Windows CI moves to HOMESERVER's
self-hosted runner (SERVER_RULES.md rule 6.1). In two steps, so the updaters on WORK and HOME never get stuck:

1. **Step A (this updater):** it accepts either `unit (ubuntu-latest)` and `unit (windows-latest)` green, or the box
   job `unit-windows` green (a Linux job that runs on pull requests only is skipped or absent on `main`, and is not
   counted). It asks GitHub's API without a token first, as before, so a public repo never sees one. Only when that
   answers 404 (a private repo, or none at that name) does it read this PC's chart-engine token and ask again with
   it, through GitHub's Actions API (the workflow runs for the commit, then each run's latest jobs, and the commit
   statuses as before), with exactly the same gate as the check runs: `git credential fill` for `https://github.com/<owner>/chart-engine.git` only (never the host alone), only
   when `credential.useHttpPath` is true for that URL, and only a fine-grained token (`github_pat_...`); never
   interactive, and never printed, logged or saved. The updater never runs `git credential approve` or `reject`
   itself (git's own fetch may store or erase a login as usual).
2. **Before step B:** both PCs re-pin with `register` (with the `-DailyAt` that PC uses), since the scheduled task
   runs its pinned copy, which changes only at `register` or `-InstallChartBridge`; `status` names the commit the
   task's copy is from. A copy pinned before step A waits on the missing `unit (windows-latest)` for good and cannot
   read a private repo.
3. **Step B (later):** `.github/workflows/test.yml` moves the Windows job to the box as `unit-windows` once the
   HOMESERVER coordinator's runner card is done, then Anthony makes the repo private. From then on, bring the clone up
   to date (its `git fetch` and pull with the token below) before any `register`.

**This PC's chart-engine token** (Anthony 2026-11-04, SERVER_RULES.md rule 8.5: a fine-grained, read-only token for
chart-engine only, never the whole-account GitHub login). Once the repo is private, once per PC, as the Windows user
the task runs as:

1. On GitHub, a fine-grained personal access token: Repository access "Only select repositories", chart-engine
   alone; Repository permissions, all read-only, as GitHub's docs give them for each call the updater makes:
   - **Actions: Read**: "List workflow runs for a repository" and "List jobs for a workflow run" (REST API docs,
     Actions, Workflow runs and Workflow jobs). The check runs call the public path uses is not available to
     fine-grained personal access tokens ("List check runs for a Git reference" names GitHub App tokens only), which is
     why the private path reads the Actions API.
   - **Commit statuses: Read**: "Get the combined status for a specific reference" (REST API docs, Commits, Commit
     statuses).
   - **Contents: Read**: to read the repo for `git fetch` (GitHub's "Repo-reading token" example in "Managing your
     personal access tokens" is contents read). **Metadata: Read** comes with it.
2. `git config --global credential.https://github.com/<owner>/chart-engine.git.useHttpPath true`, so git asks for a
   login stored for this repo's path alone (the updater reads only that).
3. A `git fetch` in the clone from a normal PowerShell window: when Git Credential Manager asks, choose **Token** and
   type the token yourself. If the fetch works without asking, stop: a broader login matched (rule 8.5's wording).

Without the token the updater reads "git fetch failed: the repo is private (or not found) and this PC has no GitHub
token for it" or "GitHub answered 404: the repo is private (or not found at <owner>/chart-engine) and this PC has no
GitHub token for it" in `update.log` and `status`, with the reason (for example `credential.useHttpPath is not
set`): nothing installed, never a CI failure.

With NinjaTrader closed, the ChartBridge version counted is the newest one `/diag` showed (or the one
`-InstallChartBridge` copied, once seen), and never above the version in `bin\Custom\AddOns\ChartBridge.cs`.

## The workspace's order ticket

The workspace trades through its **order ticket** (1.12.0, Anthony 2026-10-01), a panel of its own: instrument,
account, Armed, Qty, the bracket presets with the stop and target, Buy MKT, Sell MKT, B/E, **Close** (cancel this
instrument's orders and close its position at market; the single chart page called it Flatten), Cancel all, and the
position, P&L, stop and target cover and last fill of its instrument. It calls the very same functions as the single
chart page's order bar did until 1.22.0 (`live/trade.js`), so everything below about the order bar holds for it.

- **Every chart on the ticket's instrument takes orders while it is Armed**, in every window: Shift + left click buys,
  Shift + right click and Ctrl + left click sell, drag a working order or a bracket leg to move it, its x cancels it.
  Those charts have a gold border with a soft glow (purple before 1.39.0, house style V2). Charts on other instruments only show their orders, position and fills.
- **Switching the ticket's instrument** turns Armed off; anything still open on the old one shows as "Also open: MNQ
  +2" with its own Close.
- **One ticket for all windows** of the browser on this PC. The first window to open takes it by itself (Armed off);
  a reload takes it back. Add it in another window and it asks "Move the ticket here?"; after a move Armed is off.
  When the ticket's window closes, no other window takes it until you add it there ("Use the ticket here"). Only the ticket's window sends orders: a click, drag, Buy, Sell or B/E
  key in another window is passed to it; if it does not answer within 300 ms nothing is sent and a note says so.
- **Close, Flatten all and the top bar's Flatten all** go from the window you use, Armed or not, on the ticket's
  account (with no ticket anywhere: the last ticket's instrument, on the last account picked on this PC; KEYS's
  tooltip says which). Flatten all flattens every instrument with a position or a working order on it.
- **KEYS ON** in the top bar means a hotkey pressed now works in this window; KEYS OFF means the window does not have
  the focus, or a box, menu or dialog has it.
- Chrome or Edge (they keep the one ticket with the Web Locks API).

**With ChartBridge 0.4.0** (1.16.0) the ticket gains these, each while its switch is on (all on by default since Anthony's
2026-10-07 decision; an off line in `config.txt` turns one off, and with every off line written the ticket is as above):

- **Order Strategies** (`strategies`): a **Strategy** picker on the ticket (None is the bracket). Shift+click, Buy MKT,
  Sell MKT and their keys send the active strategy: a stop (market or limit), up to 3 targets with their shares,
  breakeven and trailing. Build them in **Settings > Order Strategies...**; each can have a key that picks it. The
  ticket shows plainly when ChartBridge manages it, resumed it after a restart, or could not (NOT MANAGED: manage the
  stop by hand).
  1.41.0: a **Bar trail** row (instead of Trailing, one trail per strategy): the stop behind the low (long) or high
  (short) of the last N completed bars of the kind picked (Minute bars of 1 to 60 minutes, or NinjaTrader's Range bars of 1
  to 400 ticks), an offset in ticks beyond, optionally only once the open profit reached a number of ticks, moved only at a
  bar close and never loosened. Only prices that traded are used: range bars' phantom bars (no trade in them) are left out
  and a range bar counts by its traded high and low. Range bars count once they are proven NinjaTrader's own (from the
  session open); until then the ticket says the bar trail is "not proven yet" and the stop stays where it is. The bar trail
  ends at the session close (the ticket says so). A bar kind ChartBridge cannot build is refused with the reason, and a
  strategy in The Desk this chart cannot use is named on the Strategies screen.
  It needs ChartBridge 0.6.11 (an older one refuses it) and a Desk that takes the `barTrail` key (an older one
  refuses the save, said under the form); see `nt8/PROTOCOL.md`, "The bar trail".
- **Merge** (`merge`): a Merge button on the ticket and a Merge key. ChartBridge joins the stops and targets of the
  position into one set at the first leg's prices; the ticket shows the result (merged, restored or failed).
- **Entry types** (`orderTypes`): in Settings pick a Limit key and a Stop key (Shift, Ctrl or Alt). Hold one with Buy
  MKT's or Sell MKT's key (at the price under the mouse) or with a chart click (Alt only): Limit gives a limit, or a
  stop-limit past the market; Stop gives a stop, or an MIT.
- **Shared by every PC**: the strategies and the hotkeys are kept in The Desk, at `deskUrl` in ChartBridge's `config.txt`
  (where ChartBridge already sends the fills; shown in Settings). When The Desk does not answer, the last copy read is
  used and shown read only; nothing you change is lost silently (it says it was not saved).

## The League tab: a past day (1.41.0)

The League tab (1.35.0, `?tab=league`) shows the shadow league's live day. A link can open a **past session date**, read
only: `http://localhost:8765/?tab=league&day=YYYY-MM-DD` (the same on `/live/`). This is the format The Desk's Agent Stats
day rows link to (The Desk's `#/lab/agents/...`; the chart page is ChartBridge's own page, so the link works on the
trading PC). The page reads `GET /api/chart-league?date=YYYY-MM-DD` from The Desk (which already takes it).

- The day is checked first: `YYYY-MM-DD`, a real calendar date, not after the league's current session date (New York time,
  from 17:00 the next date, a weekend rolls to Monday). A bad one is said plainly and the live day shows; The Desk is not asked
  for it. The current session's own date opens the live view; after 17:00 the session that just closed opens as a past day.
- The chart counts a session as in its history only when it holds a bar of that session (18:00 New York of the day before to
  17:00 of the day).
- A past day is labelled "Past day YYYY-MM-DD · read only" with a **Back to today** button; closing the tab drops the day
  from the address, so the next open is the live day. A reload keeps it.
- It shows that day's paper trades (on the NQ 1 min chart, when its 5-day history reaches the day: drag back to it) and its
  decisions. The live status (positions, flags, the spend) is today's, never that day's, so it is not shown for a past day.
- A day with no paper trade and no decision says "No league record for YYYY-MM-DD ... Not enough data to show that day."
- A past day is never drawn as the faint league marks on the live charts, nor read by the Agents panel.

## The Agents panel: a view into Legion (1.69.0)

Anthony, structure review 2026-12-09, item 11: "I would like to maintain a panel in my chart page that is a view into legion.
Whats running, days performance, position, p&l. Just so at a glance from my trading, I can also see the bots positions."
**+ Add panel > Agents** (one a layout) shows every running bot on every trading PC as Legion sees it, in plain cards (his
choice of 2026-12-10; the Drone sky of 1.38.0 is no longer mounted). Read only: there is no button that acts; the controls stay
in Legion, which **Open Legion** opens in a new window.

- **A card a running bot:** its name and its mode (**Auto**, **Copilot**, **Shadow** or **Off**), its PC and lane (the group
  and its Eval, Funded or Live stage, "one account" or "personal bot"), each account as a chip by its real name (Sim marked),
  with its position under it (side, size and average price, or Flat) and its day, then the card's **Day**. A bot placed nowhere
  and not running is not shown (Legion counts it as idle). On the personal account, where you trade too, a card shows the
  bot's own share and its own closed trades while it is flat.
- **The total line:** today's P&L of every account Legion knows (each account once), how many are not known, the bots and how
  many are in Auto, and each PC's feed age (a PC that stopped sending in amber; its cards greyed, with how long).
- A number Legion does not know says **not known**, never a guess.
- **Where it reads:** Legion's address is ChartBridge's own: the `legion` line in this PC's `config.txt` (ChartBridge 0.8.0),
  read from ChartBridge's `/diag` (`legion.url`), again each minute while the panel shows. Then Legion's `GET /api/glance`
  (Bot-Lab `legion/glance.py`) every 2 seconds, one read for the whole page, only while the panel is shown (not while the
  window is in the background, a view covers the layout or another panel is maximized over it), with no credentials. Legion
  answers it to this page's own origin only (`http://localhost:<port>`).
- **Plain words:** "Legion is not set on this PC's ChartBridge" (no `legion` line), "Cannot reach the server" (the last
  answer kept, greyed, with its age), "Nothing runs" when no bot is placed or connected.
- Tests: `test/legion-glance.test.js` (`npm test`) and `npm run smoke:agents` (`test/legion-glance-smoke.mjs`: the fake bridge
  and a made-up Legion, labelled SAMPLE DATA; screenshots `test/out/legion-glance-*.png`).

## The Bot tab (1.16.0)

With ChartBridge 0.4.0 (its bot channel is on by default; `bot = off` in `config.txt` turns it off), the workspace has a
**Bot** tab in the top bar (also `?tab=bot`), and **Pop out** opens the same thing in its own window (`bot.html`, for a third
monitor). With the switch off the Bot tab says the bot channel is off on this PC and offers nothing. The bot is a rule
program on this PC, never AI: **ChartBridge places every bot order**, inside its rails, from the bot's own parameters.

- **Library:** one slot; two shelves, Ready (L1 or higher) and Research (Shadow only). Each frozen Bot-Lab build with its
  evidence badge, one sentence, its equity curve and numbers; a click opens it full screen with the large curve, the rule
  card, the settings, the live record and "Conditions it works best in". Read from `GET /bot-library`
  (`docs/BOT_LIBRARY.md`); no file: "No frozen builds on this PC".
- **The bot's own chart** (MNQ by default) with its working entry, stop and target and its trades. ChartBridge marks the
  bot's orders (`by: "bot"`), so only the bot's show; your own orders on its account and root do not.
- **The bot's account** (Anthony 2026-10-07): the bot trades the account you choose, Sim or LIVE (Sim101 until you choose
  another). It is shown plainly with a **SIM** or **LIVE** mark (LIVE in the Armed red, never animated) next to the mode,
  in the strip, in the pop-out and on every copilot proposal. **Change account** in the bot panel lists the accounts
  ChartBridge says are tradable, each marked; a LIVE one is asked once on the page ("The bot will trade LIVE account X.
  Continue?"). ChartBridge keeps the choice in `bot-account.txt` and refuses it while the bot has a position or a working
  entry, when the account is not tradable, and when it is a copier follower or the leader.
- **Bot panel:** on or off, the account, the size, the status and heartbeat, the position and today's P&L, the mode
  (Shadow, Copilot, Auto when ChartBridge allows it; Auto asks once more), the **rails** (trades x of 5, losing trades x of
  3; amber from 70%, red from 90%; **Change the rails**: 1 to 5 trades, 1 to 3 losing trades, the bot's root or its micro
  or mini, only while the bot is flat; ChartBridge keeps them in `bot-rails.txt`), the **kill switch** (on in one click; release in
  two), the **day type** (every call logged with its time), and Today (signals and trades with each reason), Log and
  Options (sound for notices, off by default; Less motion).
- **Bot strip:** one thin line per bot across the top of the **Main** tab only; a click opens the Bot tab.
- **Pop-ups:** a corner notice for a signal, an entry or exit, a limit, a stand-down, the heartbeat lost. A **copilot
  proposal pops up wherever you are**, with the bot's reason: Accept or Reject with the buttons, or one key (The Desk's
  `accept` and `reject` hotkeys, set in the workspace's Settings; none by default; in `bot.html` the buttons). An
  unanswered proposal is never sent; when the bot withdraws it, it
  says "not answered" and goes.
- **Ghost marks:** the bot's trades, faint, on your own charts: a chart's ⋯ menu, per chart, off by default.
- **Motion** (`live/motion.js`) on the Bot tab and the Library only. The kill switch, the mode, Accept and Reject, the
  position and P&L never move; a click during an entrance acts at once. Settings > Motion: Less.

## Trading from the chart

Decided by Anthony on 2026-09-29: market buy and sell, limit and stop by clicking a price, brackets (stop
and target in ticks, per instrument, placed as an OCO pair), Flatten and Cancel all, **one click while
Armed is on**. Orders go through NinjaTrader's own order system (ChartBridge 0.3 and later, protocol v2 in
`nt8/PROTOCOL.md`), so the broker and the prop firm see NinjaTrader orders. Which accounts may trade is Anthony's call:
the checkmarks on the Account page (gate 2 below).

**Turn it on** in `Documents\NinjaTrader 8\ChartBridge\config.txt`, then recompile or restart NinjaTrader:

```
trading = true
tradeAccounts = Sim101
maxQty.MNQ = 2
maxQty.MES = 2
```

Then check the accounts that may trade on the Account page: only checked accounts can be picked for orders
(`tradeAccounts` only pre-checks its names on the first start). Use `Sim101` first.

**The order bar** (above the chart, only with ChartBridge 0.3 or later):

- **Armed** switch. Off after every page load, and it turns itself off when the account or instrument
  changes, the connection drops or ChartBridge turns trading off. While it is on, the switch is gold (1.39.0; deep red before) and the bar
  is outlined in it, and the chart has a gold outline (1.39.0; purple before) with a soft glow as in the workspace (1.13.0, Anthony; amber
  before), the legend shows ARMED with the account and the tab title starts with ARMED and names the
  instrument and the account ("ARMED · MNQ · EVAL-1", 1.6.1). **Nothing trades while it
  is off** (except Flatten, which works with Armed off, 1.11.0), and nothing asks for confirmation while it is on:
  one click sends the order. The one exception (1.13.0, Anthony): the first order with no stop after each page load
  (see NO STOP below).
- **Account** (only the checked accounts), **Qty** (a select, 1 to 9; the choices over that instrument's cap are off and
  the cap shows beside it, "max 5"; the last qty picked is remembered per instrument, 1.10.0). The chart marks this account's fills
  (1.6.0). When trading comes on the bar is on the account this tab was using (1.6.1): after a reconnect or a PIN
  entry the one it was on, after a reload of the tab the one that tab was on, in a new tab the last one picked on
  this PC; always only if it is still checked, else Sim101 with the note "Last account ... not available,
  on Sim101". The picker is ringed for a moment and a note says which account orders go to. Armed is always off
  then. Each tab keeps its own account. Other accounts with orders or a position on the instrument are named in the
  bar. With trading off the picker lists every account ChartBridge knows and still switches the fills.
- **Buy MKT / Sell MKT**.
- **Shift+click** a price on the chart to place a limit or stop at that price (1.10.0: the mouse button picks the
  side): **Shift + left click buys**, **Shift + right click sells**, and **Ctrl + left click sells** too. Ctrl and
  Shift together send nothing. The kind follows from where you click: a better price than the last trade is a limit
  (buy below, sell above), a worse one is a stop (buy above, sell below). Hold Shift over the chart to see what a
  click would buy (the label also names what a right click would sell). A plain click, a drag or a Shift+drag never
  places anything. The browser's right-click menu does not open over the chart's plot on this page.
- **Bracket**: stop and target from each fill, remembered per instrument in this browser (0 means none). The
  bracket goes on orders that open or add to a position, never on one that reduces it. 1.10.0: a preset select before
  the boxes: **Custom**, **1:1**, **1:1.5**, **1:2** (the target is the stop times the ratio, rounded, and follows the
  stop while the ratio is picked; typing the target makes it Custom), your saved presets, **Save current...** (a
  name, default like "12/24t"; up to 12) and **Delete** for the saved preset picked. A **t / pt** toggle shows and
  types the values in ticks or points (points round to the nearest tick); they are kept in ticks. With ChartBridge
  0.3.7 or newer the boxes take what ChartBridge takes (`maxBracketTicks` in `config.txt`, no limit without it; 1.13.0);
  (1.21.0: the 200-tick cap for a ChartBridge before 0.3.7 is gone). A limit or stop entry's stop and target are ticks from its
  fill and travel with it (ChartBridge 0.3.8, see below).
- **NO STOP** (1.13.0, Anthony): while the stop box is 0 a red NO STOP tag shows beside the bracket boxes. The first
  order with no stop after each page load (Buy MKT, Sell MKT, their hotkeys, a Shift+click or Ctrl+click on the chart)
  asks "No stop: send anyway?" in a strip over the top of the chart, with **Send** and **Cancel** (Cancel has the focus, so
  Enter does not send; Escape is Cancel). Cancel sends nothing; Send sends it, and nothing asks again until the page is
  loaded again. An order that reduces the position never asks, nor do Close, Flatten, Flatten all, B/E or a cancel; a
  reversal (Sell 3 while long 1) asks, since it opens a position (and, as before, goes with no bracket). The question
  never blocks anything: Flatten, Close and Flatten all work while it is open and close it, its order not sent; Armed
  going off or another instrument or account closes it too, and a Send is only for what was asked. In the workspace
  the question shows over the top bar of the window you clicked or pressed the key in, and a Close or Flatten in any
  window closes it.
- **B/E** (1.10.0, next to Flatten, needs Armed): moves the stop of the open position to break-even, the average
  price rounded a tick toward safety (long up, short down). On only with a position on this account and instrument
  and a ChartBridge stop working. It sends one move per ChartBridge stop leg, and only when the last price is past
  that price on the profitable side ("Price is not past break-even yet; the stop stays." otherwise). Stops placed in
  NinjaTrader are never touched (the note says so), and a stop already at break-even or past it is left.
- **Flatten** (works with Armed off, 1.11.0) cancels every working order on the chosen account and instrument, then closes the position at
  market. **Cancel all** cancels the working orders and leaves the position; while a position is open it
  keeps every order on the closing side (the position's stop and target, from the chart or NinjaTrader)
  and says how many it kept. Cancel those one by one with their x, or use Flatten. Its cancels go out by order id,
  at most 6 order actions in any 1.1 s (ChartBridge allows 10 a second, so Flatten always has room), the newest click
  first; once clicked it finishes whatever Armed, the account or the instrument shown do next, and the state row
  names it until the last one is sent ("Cancelling on EVAL-1 MNQ: 12 left", in amber while another account or
  instrument is shown). Nothing is locked meanwhile. A Flatten ChartBridge refuses for the rate is sent once more. If the connection drops first, a note above the chart names
  the account, the instrument and how many were not sent, until dismissed or those orders are gone (1.6.1).
- **Planned stop and target** (1.13.0, ChartBridge 0.3.8): a resting limit or stop entry shows its planned stop and
  target as lighter, finely dashed lines on every chart of its instrument, labelled "SL plan -12t" and "TP plan +24t"
  (ticks from the fill). They follow the entry while you drag it and redraw from the price ChartBridge confirms. While
  Armed, drag a planned line to change its distance (whole ticks, at least 1; a stop dragged to or past the entry,
  or a target, is refused on the page and nothing is sent), click its x to remove it, and click **+SL** or **+TP** on
  the entry's label to add it back at the bracket boxes' distance. With an older ChartBridge there are no planned
  lines and the page works as 1.12.0 did.
- Working orders show as lines with a label and a price tag (green buy, red sell; stops dashed, limits and
  targets solid). While Armed, drag a label (or its price tag) to move the order, press Escape during the
  drag (or let go outside the chart's plot) to put it back, and click the x to cancel it (a bracket leg takes its pair with it). The position
  shows as a light line at the average price with open P&L in points and dollars.
- Confirmations and refusals show in the status line; a refusal is in red with ChartBridge's reason. An
  error from ChartBridge (for example a bracket leg NinjaTrader rejected) stays on screen until dismissed.
- **Hotkeys** (1.11.0): **Settings** in the toolbar has a **Hotkeys** section with five actions, **Buy MKT**,
  **Sell MKT**, **B/E**, **Close** and **Flatten all**, and none has a key until you give it one: click the box and
  press the keys (it shows them, like `Alt+B`), or Clear. Each calls exactly what its button calls, with the same
  checks and notes: Buy MKT and Sell MKT with the Qty and bracket shown, B/E, and Close is the Flatten button (this
  account and instrument). **Flatten all** sends one Flatten for every instrument with a position or a working order
  on the order account, within ChartBridge's 10 order actions a second (paced like B/E when needed). Buy MKT, Sell MKT
  and B/E need Armed, as their buttons do; Close and Flatten all work with Armed off, like the Flatten button. A refused
  press says why. After a pick in an order bar select, or Enter in a bracket box, the focus leaves it, so a hotkey
  works at once. Refused as keys, with the reason shown and nothing saved: what
  the browser or Windows keeps (Ctrl+W, Ctrl+T, Ctrl+N, Ctrl+Tab, Ctrl+R, F5, Ctrl+L, F12, Alt+F4, Alt+Left, Alt+F,
  Ctrl+1 to Ctrl+9 and the like, any Windows key combo), the chart's own keys (A, + and =, -, /, End, the arrows,
  Delete, Escape, Tab), a modifier alone, a key that is not a letter, digit, F-key, numpad or punctuation key, and a
  combo another action has. A hotkey never fires while you type in a box or a select, while a menu or Settings is
  open, or from a held key's repeats, and the 0.4 s repeat guard applies. Kept in this browser
  (`live-hotkeys-v1`). Only the trading page has them; a mounted chart ignores them. The workspace has one more key
  of its own (1.16.0), **Maximize panel**: none by default, it fills the grid with the panel under the mouse and the same
  key puts it back. It can never be a trading key (refused both ways, with the reason shown), never fires while you
  type in a box, and is kept apart in `live-ws-keys-v1`.
- Apart from the hotkeys, no key places or changes orders (only Escape, which cancels a drag in progress), and the
  order buttons act on a mouse or touch click only: Enter or Space on a focused button sends nothing.
- A limit on the wrong side of the market (a buy limit above the last price) is refused, since it would
  fill at once; a Shift+click above the market while buying places a stop, below it a limit.

**Safety gates** (all enforced in ChartBridge; the page only adds its own checks on top):

1. Off unless `trading = true`.
2. Only an account checked on the Account page (ChartBridge 0.4.0, `accountChecks` on, the default; saved in
   `accounts.txt`). With `accountChecks = off`, only the accounts in `tradeAccounts`. Never Backtest or Playback; no
   wildcard.
3. `maxQty.<ROOT>` caps the position (default 1; ChartBridge 0.5.3: an agent's MNQ entry takes the agents' own 20 instead): the position plus working orders on the same side plus
   the new order may not exceed it. Orders that reduce the position are always allowed. A page market order that cuts
   an agent's position (an exit: no bracket, at most the position) skips the per-order qty check, and the count is held
   to that agent's cap (MNQ 20), not the page's, so Anthony can sell 5 of an agent's 20 MNQ with no `maxQty.MNQ` line
   (ChartBridge 0.5.3). Exits still working count: together they close at most the position. Selling more than the
   position, or a buy on a long, is refused (the agent owns the pair: use
   Flatten). A refusal names the cap that applied.
4. Only ChartBridge's own page: the WebSocket Origin must be `http://localhost:<port>` (pages listed in
   `allowOrigins` can read, never trade), and the page must
   sign in with the token from `GET /session` (a new one each start; 0.3.2: only for a page unlocked with
   the PIN). The page may not sit in another
   page's frame; it also refuses to arm or trade inside one.
5. Limit and stop prices on the tick grid, stops on the right side of the market, and refused when the last
   trade is more than 300 seconds old. ChartBridge 0.3.7 has no distance limit unless `config.txt` sets
   `maxTicksAway` (before 0.3.7: within 200 ticks of the last price).

**Stop and target on a resting entry (ChartBridge 0.3.8, Anthony's ATM rule; replaces 0.3.7's planned prices).** A
limit or stop entry's stop and target are distances in ticks from its ACTUAL fill: every fill of it gets its legs at
the fill price plus or minus those ticks, so they travel with the entry when it is dragged, and moving the entry onto
or past where its stop or target would be is never refused. A market entry works the same way, as before. A fill
exits at market (with an alarm) only when a trade in the last 2 seconds went through the stop level. The ticks survive
a recompile or restart (the entry's order name, `CB#tag atm s8 t16`, and `planned_brackets.txt` in ChartBridge's
folder). A `plan` message adds, changes or removes them before the fill, in ticks (`stopTicks`, `targetTicks`); the
page sends it from chart 1.13.0 (the planned lines, above; `nt8/PROTOCOL.md`). An entry still resting from 0.3.7 is converted once to ticks
from its current price, with a warning to the page.
6. Only the instruments ChartBridge serves.
7. At most 10 order actions per second per page (a `plan` counts as one, 1.13.0).

The page is tested against a fake bridge that follows the same rules (`test/fake-orders.mjs`, the
reference for ChartBridge's behaviour) with `npm test` and `npm run smoke:orders`.

## Use it

```html
<div id="chart" style="position:relative;height:600px"></div>
<script src="src/chart-engine.js"></script>
<script>
  const chart = ChartEngine.create(document.getElementById('chart'), {
    barSeconds: 60,          // 1-minute bars
    precision: 2, tick: 0.25,
  });
  chart.setBars(bars);       // [{ t, o, h, l, c, v, vw }]
  chart.setLevels(ChartEngine.util.levelLines(ChartEngine.util.sessionLevels(oneMinuteBars)));
  chart.setTrades([{ tIn, tOut, pIn, pOut, dir: 1 }]);   // optional pts: the signed result in points, for the colour (1.32.2)
  onTick(bar => chart.update(bar));        // same t updates the forming bar, a newer t adds one
  ChartEngine.mountThemePanel(chart, document.getElementById('toolbar'));
</script>
```

### Time

Bar times (`t`) are **exchange wall-clock seconds stored as if they were UTC**. For CME futures
that is New York time: 10:31 ET on Sep 29, 2026 is `Date.UTC(2026, 8, 29, 10, 31) / 1000`.
`util.zoneSeconds(unixSeconds, 'America/New_York')` converts real timestamps, and the default
`clock` does this for you. Nothing else needs time-zone math.

### Options (`create(container, options)`)

| Option | Default | What it does |
|---|---|---|
| `barSeconds` | `60` | Bar length. Intraday and daily (`86400`) both work. |
| `precision`, `tick` | `2`, `0.25` | Price decimals and the minimum price step. |
| `session` | `{ start: 64800, rthStart: 34200, rthEnd: 57600 }` | Session start (18:00, the evening before) and regular hours for shading. Use `start: 0, rthStart: null` for 24/7 markets. |
| `layers` | all on | `{ volume, vwap, levels, trades, ib }`; a level with `layer: 'ib'` shows with `ib`, the rest with `levels` |
| `theme` | Carolina blue / deep purple | Any key of `ChartEngine.DEFAULT_THEME`. |
| `clock` | New York now | Returns the current time in bar-time seconds (drives the countdown). |
| `rightOffset`, `barSpacing` | `8`, `7` | Empty bars past the last bar; starting bar width in px. |
| `room` | none | 1.14.0: empty room right of the last bar in CSS px, the same at every zoom (replaces `rightOffset` when set; the live page uses 80). |
| `grid` | `true` | 1.14.0: the price and time grid lines (the live page turns them off by default). |
| `fitOrders` | `true` | 1.14.0: the auto-fit price scale takes in every order price (working orders, bracket legs, planned lines), eased like any re-fit. The VWAP never sizes the scale. 1.42.0: `false` fits the candles only; an order line off the scale is an edge marker (`orderEdges()`). Toggled on the chart with Fit stop and target, beside the padlock. |
| `fitButton` | as `lockButton` | 1.42.0: the Fit stop and target toggle left of the padlock in the corner under the price axis. |
| `motion` | `{ zoom: 75, fit: 120, candle: 55, follow: 110, friction: 325 }` | Time constants in ms. These are the approved feel; change with care. |
| `unit` | `'pt'` | Suffix on trade result chips. Set `label` on a trade to override. |
| `pointValue` | `0` | Dollars per point, for the position line's open P&L (or pass it to `setPosition`). |

### Methods

`setBars(bars, { barSeconds })` · `update(bar)` · `setLevels(list)` · `getLevels()` · `setTrades(list)` ·
`setLayers(partial)` · `setTheme(partial)` · `getTheme()` · `colors()` · `setPaused(bool)` ·
`setBarSeconds(sec)` · `goLive()` · `reset()` · `isLive()` · `bars()` · `stats()` · `resize()` ·
`destroy()` · `on('legend', fn)` · `on('live', fn)` · `on('error', fn)` · 1.14.0: `setGrid(on)` · `getGrid()` ·
`setRoom(px)` · `room()` (`{ px, bars, gap }`) · `priceScale()` (`{ lo, hi, target, auto, plotHeight }`) · `vwapMarker()` ·
`lastBar()` · `atr(period)` (the closed bars' ATR, NinjaTrader's) · `setFitTop(px)` (room kept at the top of the
price scale) · `getFitTop()` · `on('bubble', fn)` (the large-order bubble under the mouse, or null) · `bubbleHover()` · `bubbles()` ·
`setProfileLines({ poc, vah, val })` · `getProfileLines()` (the developing profile lines) · `setVwapSource(fn)` (a page's own VWAP per bar) · `redraw()` ·
`setScaleLock(on)` · `scaleLock()` · `on('scaleLock', fn)` (the price scale lock; option `lockButton`) · 1.42.0:
`setFitOrders(on)` · `fitOrders()` · `on('fitOrders', fn)` (Fit stop and target, the toggle beside the lock; option `fitButton`) ·
`orderEdges()` (with the fit off, the order lines off the scale as drawn: `[{ id, price, up, text, x, y, w, h }]`) · 1.16.0:
`on('drawn', fn)` (after each frame drawn) · `vwapAt(i)` (the VWAP drawn at bar i); the auto-fit keeps the bubbles in
view inside the plot (`util.fitRange`'s `bub`); the delta core's bars carry `big` (the largest single trade)

Volume profile (1.6.0): `new ChartEngine.VolumeProfile({ tick, rowTicks, valueArea, rth })` counts
trades (`add(t, price, v)`) into rows with a POC and value area, per 18:00 ET session, or with `rth: true` only
9:30:00 up to 16:00:00 ET. `setProfile(profile | null)` hands one to the chart, drawn while the `vp` layer is on
(`setLayers({ vp: true })`, off by default) as bars from the right edge of the plot behind the candles; the chart
redraws on its own when the profile changes.

Move profile (the reset build, item 13c, the Profile tool): `setTool('profile')`, then a drag across a move (or a click at
each end) picks whole bars and draws the volume at each price over that span, its POC and its 70% value area, with a tag box
(the span in New York, the move in points, the contracts, EXACT or ESTIMATED, an x). One at a time on the chart; Escape, its
x, a new one or `clearMoveProfile()` clears it. 1.69.0: drag an edge to widen or narrow the span, or the histogram or the tag
box to slide it (whole bars); on release it is measured again, `'moveProfile'` tells the new one and EXACT is asked again. It is never a drawing: not in `getDrawings()`, never on `'drawings'`, never
saved. `moveProfile()` is the one shown (`{ from, to, exact, poc, vah, val, high, low, points, total, vaVolume, rows }`, or
null) and `on('moveProfile', fn)` tells each change. Its volume comes from `setMoveSource({ minutes, exact })`:
- `minutes(from, to)`: the page's 1 minute bars `[{ t, h, l, v }]` (the whole list will do). The ESTIMATE spreads each
  minute's volume evenly over its high to low, in ticks; used when the first bar is at or before the span's start, else the
  chart's own bars in the span are spread the same way. The live page passes its 1 minute bars.
- `exact({ from, to, tick })`, the EXACT hook: the volume at each price for the span `[from, to)` (bar time, New York wall
  clock seconds), for ChartBridge's per minute session table. Return `{ whole: true, rows: [[price, volume], ...] }` (prices
  in points) when the answer covers the whole span, or a Promise of it. It is asked once, when a profile is made; only an
  answer with `whole: true` and rows, for the profile still shown, is used and the tag says EXACT. Anything else (null, no
  `whole`, a throw, a rejected Promise) keeps the ESTIMATE and the tag says ESTIMATED. A mounted live chart takes it as the
  mount's `moveExact({ root, from, to, tick })` option (live/live.js), for the instrument shown.
The pure parts are `util.moveRows(bars, { tick, from, to, barSeconds })` and `util.moveProfile(rows, { tick, share })`.

Chart signals (1.12.1): `new ChartEngine.Absorption({ settings, floorAt, tick })`, `new ChartEngine.LargePrints({ floorAt,
auto, tick })` and `new ChartEngine.DeltaDivergence({ settings })`, fed by the page (`add(...)`, `update(bars, valueAt)`);
`setSignals({ absorption, bubbles, divergence, version })` hands them to the chart, drawn while the `absorption`,
`bubbles` and `divergence` layers are on; the chart redraws when `version` changes.

Cumulative delta (1.7.0): `new ChartEngine.CumulativeDelta({ sessionStart, seconds, coveredFrom })` counts trades
(`add(t, v, side, barT, method)`, side 1 buy, -1 sell, 0 or none unknown) into one candle per price bar of the
running buys minus sells, from 0 at each 18:00 ET session, from `coveredFrom` on (the start of the page's
window of trades with measured sides). `addSecond(t, buy, sell, unknown, barT, big)` counts one second of ChartBridge 0.6.25's delta
table at once (the cumulative moves once by buy minus sell; `big` the second's largest trade, the bar's `big` the largest of them,
`bigMissing` when one was not known). `setDelta(delta | null)` hands one to the chart, drawn in a pane below the plot while the `delta` layer is on;
`setDeltaView({ mode: 'cum' | 'bar', ratio, note, reason, missed, start })` (`start`: say "since 18:00 ET" also for a session counted from its start), `deltaPane()`, `deltaToY(v)` and
`on('paneResize', { ratio, height, done })` for the divider.

Studies (1.34.0): `setStudies({ ema: [9, 21, 0], sma: [20, 50, 200], bands: { len, dev, basis, fill }, rsi: { len, lo, hi } })`
(only the fields given change; an MA line 0 is off) and `getStudies()`; each drawn while its layer is on (`ema`, `sma`,
`bands` on the plot, `rsi` in the lower pane, under the delta pane when both are on, one height for both), from the bar
closes. `studiesAt(i)` reads the values at bar i, `rsiPane()` (`{ on, top, height, value, lo, hi, len }`) and `rsiToY(v)`
where the RSI is.

Orders (1.3.0): `setOrders(list)` · `setPosition({ qty, avgPrice } | null, { pointValue })` ·
`setOrderEditing(bool)` · `setOrderPreview(fn)` · `orderHandles()` · `priceToY(price)` · `yToPrice(y)` ·
`on('orderMove', { id, price })` · `on('orderCancel', { id })` · `on('orderPlace', { price })`. The chart only
asks; the page decides what to send. Order lines are display only until `setOrderEditing(true)`. 1.13.0: an item
with `plan: { parent, offset, role }` is a planned line drawn `offset` ticks from its parent order (following it while
the parent is dragged; its `orderMove` also has `from`, the parent price it was drawn from), and `adds: ['stop', 'target']` on an order draws "+SL" / "+TP" cells that fire
`on('orderPlanAdd', { id, which })`.

`on('legend')` fires with `{ bar, prev, index, forming, hovering }` whenever the bar under the
crosshair (or the forming bar) changes, so a page can draw its own OHLC legend.
`on('error')` (1.5.1) fires with `{ message, error }` when drawing a frame throws (the chart keeps running, and
each message is reported at most once per 5 s), and with `null` at the next clean frame.

### Helpers (`ChartEngine.util`)

`aggregate(bars, seconds)` rolls fine bars up; `foldLast(bars, seconds)` rebuilds just the newest one
for live updates; `addSessionVwap(bars, sessionStart)`; `sessionLevels(bars, opts)` gives prior-day
high/low/close, overnight high/low and the prior session's 70% value area; `levelLines(levels)` turns
those into styled lines; `initialBalance(data, opts)` (1.5.3) gives today's 1-hour Initial Balance (9:30 to
10:30 ET) from 1-minute bars or trades, with its state (`before`, `forming`, `locked`, or why there is none), and
`ibLines(ib)` turns it into lines; `rthDay(t)` and `nyseHolidays(year)` say which days have a regular session;
`profileRects(columns, view, emit)` lays out a volume profile's bars (1.6.0); plus
formatting and color helpers (`readableOn`, `legible`, `onGround`, `mix`, `buildTheme`); 1.14.0: `roomBars(px, spacing,
bars)`, `fitRange(lo, hi, extraPrices, plotHeight, tick, volume)`, `fmtRemain(seconds)`, `barRemain(t, barSeconds, now)`,
`atr(bars, period, count)`, 1.34.0: `smaSeries(closes, len)`, `emaSeries(closes, len)`, `bollinger(closes, len, dev)`,
`rsiSeries(closes, len)` (and one bar of each: `smaAt`, `emaAt`, `bandsAt`, `rsiAt`), `pctFrom(price, base)`, `bubbleRadius(size, floor)`, `rthVwap(bars, opts)`, `rthVwapUpdate(series, bars, opts)`, `vwapAt(series, time)`
and `PD_POC_DASH`.

## Colors

Defaults: bull `#4B9CD3` (Carolina blue), bear `#6D28D9` (deep purple), VWAP `#B69CFF`; the chart signals (1.12.1) a toned
cyan `#38DCE8` and warm yellow `#F3D84A`, with outlines `#9CF1F7` and `#FFEC8F` (theme keys `sigBull`, `sigBullLine`,
`sigBear`, `sigBearLine`; CHART_STYLE `--sig-bull`, `--sig-bull-line`, `--sig-bear`, `--sig-bear-line`).
`mountThemePanel(chart, host)` adds a **Colors** button with presets and pickers; choices are saved in
that browser. Its options (1.9.0): `vwap: false` leaves the VWAP picker out (the live page sets the VWAP in its gear),
`note` replaces the line at its foot, and the returned `slot` is an empty element above Reset for a page's own rows
(the live page's named chart and indicator presets). Trade marks use the house trade colors on purpose: entries are green (long) or red
(short), results are green (profit) or red (loss). Text drawn in a candle color is lightened
automatically so it stays readable.

**Background (1.5.3):** the panel's Background presets (Dark, the default; Black; Blue-grey; Light) and a picker
for any color set `theme.bg`. On the default ground every color is the locked palette. On any other ground
`buildTheme` derives the grid, axes, text and tags from it and moves every colored mark (candles, VWAP, levels,
trade and order colors) just enough to read, once per change, never per frame, keeping bull and bear, buy and sell,
and the IB high and low apart on every ground (buy and sell keep their green and red, outlined where needed). `getTheme()` returns the colors as chosen; `colors()` the colors as
drawn, including `text2`, `legendBg` and `ground` for a page's own legend; `util.chromeColors(colors())` gives the CSS
colors for a page's toolbar, and the live page's order bar, on any ground but the default (null there; 1.9.0, before
only on a light ground), which the live page and the demo apply.

## Develop

```sh
npm test          # unit tests (Node 20+, no install needed); with pwsh or Windows PowerShell also the updater's tests
npm i && npm run smoke   # drives the demo in Chromium, screenshots in test/out/
npm run smoke:live       # a mounted chart with its own toolbar (test/chart-host.html) against the fake bridge on the current protocol, read only
npm run smoke:orders     # order entry on the workspace's order ticket against the fake bridge (protocol v2)
npm run smoke:settings   # saved choices survive a reload and a second chart tab
npm run smoke:hotkeys    # trading hotkeys: set in Settings, each sends what its button sends, refused combos, typing, reload, mounted
npm run smoke:strategies # 0.4.0 on the ticket (fake bridge --v3, a fake Desk): every off line shows nothing new; by default strategies, Merge, entry types, shared keys
npm run smoke:embed      # ChartLive.mount in a plain host page: read only, reconnects, destroy, two panes, storage prefixes
npm run smoke:pin        # the PIN on ChartBridge's page: set, unlock, reload, a restart mid-session, change, forgotten PIN
npm run smoke:perf       # Range 40 with 33 hours of sample ticks and a busy feed: the chart keeps drawing, no long frames
npm run smoke:ib         # Initial balance forming, locked, on every view and mounted; the Background presets, saved per prefix
npm run smoke:live-first # the served window and the session table: exact range bars, profile and VWAP against the fake's tape
npm run smoke:update     # "Update ready: reload when flat" with an open position: never over the order bar or the chart, never reloads
npm run smoke:bot        # the Bot tab against the fake's v3 bot channel: strip, Library, panel, proposals, pop-out, switch off
npm run smoke:quoterows  # a Quote board's markets menu: hide YM and ZN on one board, reload, the other board unaffected
npm run smoke:v038       # the page with a ChartBridge without v3: no new control, no v3 message; V115_ROOT=dir compares the orders with 1.15.0
npm run smoke:fit        # Fit stop and target: on, the stop and target in view; off, edge markers, the view still, a drag unchanged
npm run smoke:brand      # the IMPERIUM over AUREUS wordmark in the 40 px bar at 1600 and 1000 px, legible, Cinzel nowhere else
npm run perf:bot         # the Bot tab's entrance and Library playing while its live chart draws: the chart's gates hold
node test/perf-live.mjs --view=range --et=01:30   # the full measurement (frames, ticks, GC, heap); --root=DIR for another checkout
npm run check:nt8        # compile ChartBridge as C# 5 against stand-in NinjaTrader types (needs mono-mcs)
npm run check:orders     # the order gates, the PIN, the seam, trade sides, the served window, the daily bars and the 0.3.7 data side under Mono
```

Several checkouts at once on one machine: give each its own build file and smoke port, for example
`CHARTBRIDGE_ORDERS_EXE=$PWD/.orders.exe CHARTBRIDGE_CHECK_DLL=$PWD/.check.dll npm run check:orders` and
`ORDERS_SMOKE_PORT=27396 npm run smoke:orders` (the defaults are a build of its own per run of check:orders (`chartbridge-orders-<pid>.exe` in `$TMPDIR` or `/tmp`, deleted after), `/tmp/chartbridge-check.dll`
and port 8796).

Keep `CHART_STYLE.md` in step with the code, add a line to `CHANGELOG.md`, and bump the version in
`package.json` and `src/chart-engine.js` for every release.

## License

MIT, see [LICENSE](LICENSE). Copyright (c) 2026 Manrae.
