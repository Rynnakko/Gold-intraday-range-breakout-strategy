# Gold Intraday Range Breakout Strategy – Variant 2

A cTrader cBot (C#, cAlgo API) that trades a breakout of a morning range on gold (XAUUSD), with a recovery trade. It is shared for study and testing.

## Status – please read this first

- **This is work in progress, not a finished or proven strategy.**
- The trading mechanics are complete: the morning range (the "zone"), the breakout entries, the stop-loss and take-profit, the recovery trade and the session close.
- What is **not** finished is the part that decides **which days to trade**. The bot has only two simple day filters so far (D1 and D2, below). They are examples of how a day filter can work, not proven rules.
- So far the strategy has been studied mainly in backtests over **one fixed historical period**, in which the days to trade were picked in advance from a fixed list of dates. A result like that says little about how the bot would do on days it has not seen. That list is not part of this release.
- Nothing here is a recommendation: no settings in this repository are meant to be good, and no backtest results are shown.

## The settings start empty on purpose

Every choice starts at `Not_Selected` and every number at `0`. The bot does not start until every choice is made and every number is valid – the risk, the two take-profit factors and the recovery multiplier cannot be `0`. Until then, the Log lists everything that is missing or not valid, and no order is placed.

Choosing the values – and testing them in backtests and on a demo account – is up to you.

## Example settings (not tuned)

File: `Gold Intraday Range Breakout Strategy Variant 2, XAUUSD m1, example settings (not tuned).cbotset`

- They exist only so that you can see the bot run without filling in every setting yourself.
- They are **not** the values used in any research, they are **not** tuned, they are **not** meant to be good, and they do **not** hint at good values.
- How they were chosen: every choice is simply the first option of its list (with one exception for safety: *Close Only This Bot's Own Trades* = `Yes`); every number is a round, made-up value; the session times are an arbitrary afternoon window.
- A backtest with them may well lose money. Do not use them on a live account.

## How it trades

- **The zone:** every trading day the bot measures a morning range – the highest high and the lowest low of the one-minute candles from *Zone Start* to *Zone End*.
- **The entry:** from the order time on, a normal trade opens when the price breaks out of the zone – above the zone high plus an offset (a buy) or below the zone low minus an offset (a sell). Its stop-loss lies beyond the opposite edge of the zone; its take-profit is a factor of its stop distance.
- **The recovery:** if the normal trade is stopped out, a larger trade in the other direction – the recovery – opens at the normal trade's stop-loss, with its own stop-loss and take-profit.
- **The session close:** at the session close every open trade is closed and every waiting order is cancelled (see *Running it next to other bots* below).
- **The day filters (D-rules):** D1 skips a day whose night range was too large; D2 skips the dates you list (written `yyyy-MM-dd`, separated by `;`).

Every setting has a description in cTrader. The times are in the bot's own time zone, Eastern European Time (cTrader's "GTB Standard Time").

## How to use it in cTrader

- Create a new cBot in cTrader's Algo section (C#), replace the template code with the contents of `Gold Intraday Range Breakout Strategy Variant 2.cs`, save and build it.
- Add an instance on **XAUUSD** with the **one-minute (m1)** chart.
- Fill in every setting – or load the example settings file into the instance as a parameter set.
- Run a backtest first. If you go further, use a demo account before anything else.

## Running it next to other bots

The setting *Close Only This Bot's Own Trades* decides which trades the bot's closing steps touch (the session close, the start of a new day, the safety net after the session close, and stopping the bot):

- `Yes` – only this bot's own trades and orders (their labels start with `GIRB2_`); any other trade or order on the same symbol in the account is left alone.
- `No` – every open trade on the symbol in the account is closed and every waiting order cancelled, whoever placed them.

In a backtest, where the bot trades alone, both give the same trades.

## Versions

Each release is a new file with the next variant number in its name – Variant 2, Variant 3, and so on. **The highest number is the newest.** Each variant labels its trades with its own prefix (`GIRB2_` for Variant 2). Variant 1 was an internal first draft and was not published.

## Risk notice

Trading leveraged products such as CFDs carries a high risk of losing money quickly. This code is shared for study only. It is not financial advice and comes with no warranty of any kind. Use it at your own risk, and on a demo account first.

## License

MIT – see the `LICENSE` file.
