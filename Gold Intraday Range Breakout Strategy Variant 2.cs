// =====================================================================================================================
//  Gold Intraday Range Breakout Strategy Variant 2
//  A cTrader cBot (C#, cAlgo API) that trades an intraday range breakout on gold (XAUUSD), with a recovery trade.
//
//  HOW IT TRADES, IN PLAIN WORDS
//   1. The zone: every trading day the bot measures a morning range - the highest high and the lowest low of the
//      one-minute candles from 'Zone Start' to 'Zone End'.
//   2. The entry: from the order time on, a normal trade opens when the price breaks out of the zone - above the zone
//      high plus an offset (a buy) or below the zone low minus an offset (a sell). Its stop-loss lies beyond the
//      opposite zone edge; its take-profit is a factor of its stop distance.
//   3. The recovery: if the normal trade is stopped out, a larger trade in the other direction - the recovery - opens
//      at the normal trade's stop-loss, with its own stop-loss and take-profit.
//   4. The session close: at the session close every open trade is closed and every waiting order is cancelled -
//      on the symbol, or only the bot's own (the setting 'Close Only This Bot's Own Trades').
//   5. Filters (the D-rules) can skip a day: D1 skips a day whose night range was too large, D2 skips dates you list.
//
//  THE SETTINGS START EMPTY ON PURPOSE
//   This public variant comes without working values: every choice starts at Not_Selected and every number at 0.
//   The bot does not start until every choice is made and every number is valid (the risk, the take-profit factors
//   and the recovery multiplier cannot be 0); its Log then lists what is missing or not valid.
//   Choosing values - and testing them in backtests and on a demo account - is up to the user.
//
//  VERSIONS
//   Each new release gets the next variant number in its name (Variant 2, Variant 3, ...): the highest number is
//   the newest. Its trades are labelled with the variant's own prefix.
//
//  HOW TO USE IT
//   In cTrader: create a new cBot, paste this file in, build it, fill in every setting (or load a settings
//   file), and run a backtest first.
//   Times are in the bot's time zone, Eastern European Time (cTrader's 'GTB Standard Time').
//
//  RISK NOTICE
//   Trading leveraged products carries a high risk of losing money. This code is shared for study only. It is not
//   financial advice and comes with no warranty of any kind. Use it at your own risk, and on a demo account first.
// =====================================================================================================================

using System;
using System.Collections.Generic;
using System.Globalization;
using cAlgo.API;

public enum BarTimestampOption { Not_Selected, No, Yes }
public enum TradingDaysSource { Not_Selected, D_Rules, Every_Day_No_Rules }
public enum NightRangeUnit { Not_Selected, Dollars, Percent_Of_Price, Both_Limits }
public enum OffsetMode { Not_Selected, Fixed_Price, Percent_Of_Zone_Range }
public enum RecoveryEntryOption { Not_Selected, Zone_Price, Actual_Stop_Of_The_Normal_Trade }
public enum RiskCurrencyOption { Not_Selected, Account_Currency, US_Dollars }
public enum RiskModeOption { Not_Selected, Fixed_Normal_Risk, Exponential_Pct_Of_Highest_Balance }
public enum SizeRoundingOption { Not_Selected, Down, Nearest }
public enum EntryModeOption { Not_Selected, Stop_Order, Candle_Close, Price_Check }
public enum EntryCheckTimingOption { Not_Selected, Every_Price, First_Price_Of_Each_Minute }
public enum TakeProfitModeOption { Not_Selected, At_The_Target_By_The_Broker, Hold_Past_Target }
public enum StopTargetBase { Not_Selected, Zone_Prices, The_Fill }
public enum SecondLegTPOption { Not_Selected, Same_As_First_Leg, After_First_Leg_Closes }
public enum RecoverySizeOption { Not_Selected, Full_Size_Split_Into_Orders, Capped_At_The_Largest_Order }
public enum YesNo { Not_Selected, No, Yes }
public enum RecoveryPlacementOption { Not_Selected, Deferred, Pre_Placed, Price_Comparison }
public enum SlippageRecoveryOption { Not_Selected, Standard, Fixed_Ratio, Flex_Ratio }
public enum ConfirmationTimeframeOption { Not_Selected, Minute, Minute5, Minute15, Minute30, Hour, Hour4, Daily }
public enum SplitOrderOption { Not_Selected, Largest_First, Rest_First_So_Largest_Fills_First }

// The cBot. Its settings come first, then its state, the start-up (OnStart), the steps run on every
// price (OnTick) and the helpers they use.
[Robot(TimeZone = TimeZones.GTBStandardTime, AccessRights = AccessRights.None)]
public class GoldIntradayRangeBreakoutStrategyVariant2 : Robot
{
    private const string BotVersion = "Gold Intraday Range Breakout Strategy Variant 2";

    // --- Which days the bot trades, and the D-rules (the filters that can skip a day) ---
    [Parameter("Trading Days", DefaultValue = TradingDaysSource.Not_Selected, Group = "Trading Days",
               Description = "WHICH DAYS THE BOT TRADES.\n\nD_Rules: every day with a valid zone, except the days the D-rules (D1, D2) skip.\n\nEvery_Day_No_Rules: every day with a valid zone; the D-rules are not used.")]
    public TradingDaysSource DaysSource { get; set; }

    [Parameter("D1: Night Range Rule", DefaultValue = YesNo.Not_Selected, Group = "D-rules",
               Description = "D1 - THE NIGHT RANGE RULE (used only when 'Trading Days' = D_Rules).\n\nYes: at the order time the bot measures the night - the highest high minus the lowest low of today's one-minute candles that start before the zone start. A day whose night is above the limit gets no orders.\n\nNo: D1 is off.")]
    public YesNo D1OnSetting { get; set; }
    private bool D1On;

    [Parameter("D1: Night Range Unit", DefaultValue = NightRangeUnit.Not_Selected, Group = "D-rules",
               Description = "WHAT D1's LIMIT IS MEASURED IN.\n\nDollars: the night's size in price units, compared with 'D1: Max Night Range (price units)'.\n\nPercent_Of_Price: the night's size as a % of the price (the middle of today's zone), compared with 'D1: Max Night Range (% of price)'. A % limit moves with the price level.\n\nBoth_Limits: both limits apply; a night above either one skips the day.")]
    public NightRangeUnit D1Unit { get; set; }

    [Parameter("D1: Max Night Range (price units)", DefaultValue = 0.0, MinValue = 0, Group = "D-rules",
               Description = "D1's limit in price units (used when 'D1: Night Range Unit' = Dollars or Both_Limits). A day whose night is above it gets no orders.")]
    public double D1MaxUsd { get; set; }

    [Parameter("D1: Max Night Range (% of price)", DefaultValue = 0.0, MinValue = 0, Group = "D-rules",
               Description = "D1's limit as a % of the price (used when 'D1: Night Range Unit' = Percent_Of_Price or Both_Limits). A day whose night is above it gets no orders.")]
    public double D1MaxPct { get; set; }

    [Parameter("D2: Skip Listed Dates", DefaultValue = YesNo.Not_Selected, Group = "D-rules",
               Description = "D2 - SKIP LISTED DATES (used only when 'Trading Days' = D_Rules).\n\nYes: no orders on the dates listed in 'D2: Dates' - for example days of scheduled news you want to avoid.\n\nNo: D2 is off.")]
    public YesNo D2OnSetting { get; set; }
    private bool D2On;

    [Parameter("D2: Dates (yyyy-MM-dd; separated by ;)", DefaultValue = "", Group = "D-rules",
               Description = "The dates D2 skips, written yyyy-MM-dd and separated by ; - for example 2031-01-14;2031-02-11. May stay empty when D2 is off.")]
    public string D2Dates { get; set; }

    // --- Risk and trade size ---
    [Parameter("Normal Risk (loss if a normal trade hits its stop-loss)", DefaultValue = 0.0, MinValue = 0, Group = "Risk",
               Description = "How much a normal trade loses if it hits its stop-loss, in the currency chosen in 'Normal Risk Currency' (used with Risk Mode = Fixed_Normal_Risk). The trade size = this amount / the stop distance. It must be above 0 before the bot starts.")]
    public double NormRisk { get; set; }

    [Parameter("Normal Risk Currency", DefaultValue = RiskCurrencyOption.Not_Selected, Group = "Risk",
               Description = "WHICH CURRENCY 'Normal Risk' IS IN.\n\nAccount_Currency: the account's own currency.\n\nUS_Dollars: US dollars, whatever the account currency (the symbol's prices must be in USD).")]
    public RiskCurrencyOption RiskCurrency { get; set; }

    [Parameter("Risk Mode", DefaultValue = RiskModeOption.Not_Selected, Group = "Risk",
               Description = "WHAT A NORMAL TRADE RISKS.\n\nFixed_Normal_Risk: about 'Normal Risk' per normal trade.\n\nExponential_Pct_Of_Highest_Balance: about 'Risk % Of The Highest Balance' of the highest balance the account has had since the bot started (or of 'Highest Balance To Start From', if that is larger), in the account's currency. The risk grows with the account and does not shrink in a drawdown.")]
    public RiskModeOption RiskMode { get; set; }

    [Parameter("Risk % Of The Highest Balance", DefaultValue = 0.0, MinValue = 0, MaxValue = 100, Group = "Risk",
               Description = "Used only with Risk Mode = Exponential_Pct_Of_Highest_Balance: the loss of a normal trade that hits its stop-loss, as a % of the highest balance the account has had. It must be above 0 when that Risk Mode is chosen.")]
    public double RiskPctOfPeak { get; set; }

    [Parameter("Highest Balance To Start From", DefaultValue = 0.0, MinValue = 0, Group = "Risk",
               Description = "Used only with Risk Mode = Exponential_Pct_Of_Highest_Balance. The bot remembers the highest balance only while it runs; after a restart, enter the earlier highest balance here so the risk continues from it. 0 = start from the balance when the bot starts.")]
    public double PeakStart { get; set; }

    [Parameter("Size Rounding", DefaultValue = SizeRoundingOption.Not_Selected, Group = "Risk",
               Description = "HOW THE NORMAL TRADE SIZE IS ROUNDED TO WHOLE UNITS.\n\nDown: rounded down, so a normal stop-out never loses more than planned.\n\nNearest: rounded to the nearest whole unit.")]
    public SizeRoundingOption SizeRounding { get; set; }

    [Parameter("Recovery Multiplier (x the normal size)", DefaultValue = 0, MinValue = 0, Group = "Risk",
               Description = "The recovery trade's size = this x the normal trade's size (a whole number). It must be 1 or more before the bot starts.")]
    public int RecovMultiplier { get; set; }

    [Parameter("Max Normal Lots Per Trade (0 = no cap)", DefaultValue = 0.0, MinValue = 0, Group = "Risk",
               Description = "The largest normal trade size in lots; decimals allowed. 0 = no cap.")]
    public double MaxLots { get; set; }

    [Parameter("Margin Warning In The Log", DefaultValue = YesNo.Not_Selected, Group = "Risk",
               Description = "Yes: when the bot places a recovery order, it writes a Log line if the account's money will not hold the margin of the full recovery when it triggers. It changes no order.\n\nNo: no such Log line.")]
    public YesNo MarginWarningSetting { get; set; }
    private bool MarginWarning;

    // --- How far beyond the zone the entries and stop-losses lie: in price units, or as a % of the zone range ---
    [Parameter("Normal Entry Offset (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - Fixed Price",
               Description = "Used when 'Normal Entry Offset Type' = Fixed_Price: how far beyond the zone the normal entry levels are - the buy level = zone high + this, the sell level = zone low - this.")]
    public double NormEntryOffset { get; set; }

    [Parameter("Normal Stop-Loss Offset (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - Fixed Price",
               Description = "Used when 'Normal Stop-Loss Offset Type' = Fixed_Price: how far beyond the opposite zone edge the normal stop-loss is - a buy's stop-loss = zone low - this, a sell's = zone high + this.")]
    public double NormSLOffset { get; set; }

    [Parameter("Recovery Entry Offset (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - Fixed Price",
               Description = "Used when 'Recovery Entry Offset Type' = Fixed_Price: how far beyond the zone the recovery's stop order waits - the recovery sell at zone low - this, the recovery buy at zone high + this.")]
    public double RecovEntryOffset { get; set; }

    [Parameter("Recovery Stop-Loss Offset (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - Fixed Price",
               Description = "Used when 'Recovery Stop-Loss Offset Type' = Fixed_Price: how far beyond the other zone edge the recovery's stop-loss is.")]
    public double RecovSLOffset { get; set; }

    [Parameter("Normal Entry Offset Type", DefaultValue = OffsetMode.Not_Selected, Group = "Offsets - % of Zone Range",
               Description = "HOW THE NORMAL ENTRY OFFSET IS MEASURED.\n\nFixed_Price: the price units in 'Normal Entry Offset (price units)'.\n\nPercent_Of_Zone_Range: the day's zone range x 'Normal Entry Offset (% of the zone range)'.")]
    public OffsetMode NormEntryType { get; set; }

    [Parameter("Normal Entry Offset (% of the zone range)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - % of Zone Range",
               Description = "Used when 'Normal Entry Offset Type' = Percent_Of_Zone_Range: how far beyond the zone the normal entry levels are, as a % of the day's zone range.")]
    public double NormEntryPct { get; set; }

    [Parameter("Normal Stop-Loss Offset Type", DefaultValue = OffsetMode.Not_Selected, Group = "Offsets - % of Zone Range",
               Description = "HOW THE NORMAL STOP-LOSS OFFSET IS MEASURED.\n\nFixed_Price: the price units in 'Normal Stop-Loss Offset (price units)'.\n\nPercent_Of_Zone_Range: the day's zone range x 'Normal Stop-Loss Offset (% of the zone range)'.")]
    public OffsetMode NormSLType { get; set; }

    [Parameter("Normal Stop-Loss Offset (% of the zone range)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - % of Zone Range",
               Description = "Used when 'Normal Stop-Loss Offset Type' = Percent_Of_Zone_Range: how far beyond the opposite zone edge the normal stop-loss is, as a % of the day's zone range.")]
    public double NormSLPct { get; set; }

    [Parameter("Recovery Entry Offset Type", DefaultValue = OffsetMode.Not_Selected, Group = "Offsets - % of Zone Range",
               Description = "HOW THE RECOVERY ENTRY OFFSET IS MEASURED.\n\nFixed_Price: the price units in 'Recovery Entry Offset (price units)'.\n\nPercent_Of_Zone_Range: the day's zone range x 'Recovery Entry Offset (% of the zone range)'.")]
    public OffsetMode RecovEntryType { get; set; }

    [Parameter("Recovery Entry Offset (% of the zone range)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - % of Zone Range",
               Description = "Used when 'Recovery Entry Offset Type' = Percent_Of_Zone_Range: how far beyond the zone the recovery's stop order waits, as a % of the day's zone range. With 'Recovery Entry Price' = Actual_Stop_Of_The_Normal_Trade the recovery waits at the normal trade's own stop-loss instead, but this % still counts in the recovery's stop distance.")]
    public double RecovEntryPct { get; set; }

    [Parameter("Recovery Stop-Loss Offset Type", DefaultValue = OffsetMode.Not_Selected, Group = "Offsets - % of Zone Range",
               Description = "HOW THE RECOVERY STOP-LOSS OFFSET IS MEASURED.\n\nFixed_Price: the price units in 'Recovery Stop-Loss Offset (price units)'.\n\nPercent_Of_Zone_Range: the day's zone range x 'Recovery Stop-Loss Offset (% of the zone range)'.")]
    public OffsetMode RecovSLType { get; set; }

    [Parameter("Recovery Stop-Loss Offset (% of the zone range)", DefaultValue = 0.0, MinValue = 0, Group = "Offsets - % of Zone Range",
               Description = "Used when 'Recovery Stop-Loss Offset Type' = Percent_Of_Zone_Range: how far beyond the other zone edge the recovery's stop-loss is, as a % of the day's zone range. The recovery's stop distance = the zone range + its entry offset + its stop-loss offset.")]
    public double RecovSLPct { get; set; }

    // --- Where the recovery order waits ---
    [Parameter("Recovery Entry Price", DefaultValue = RecoveryEntryOption.Not_Selected, Group = "Recovery Entry Price",
               Description = "WHERE THE RECOVERY'S STOP ORDER WAITS.\n\nZone_Price: at the price worked out from the zone at the order time.\n\nActual_Stop_Of_The_Normal_Trade: exactly at the normal trade's own stop-loss price, which follows the normal trade's real fill.")]
    public RecoveryEntryOption RecovEntryMode { get; set; }

    // --- Take-profit ---
    [Parameter("Normal Take-Profit Factor (x the stop distance)", DefaultValue = 0.0, MinValue = 0, Group = "Take-Profit",
               Description = "The normal trade's take-profit distance = this factor x its stop distance. It must be above 0 before the bot starts.")]
    public double NormTPK { get; set; }

    [Parameter("Recovery Take-Profit Factor (x the stop distance)", DefaultValue = 0.0, MinValue = 0, Group = "Take-Profit",
               Description = "The recovery trade's take-profit distance = this factor x its stop distance. It must be above 0 before the bot starts.")]
    public double RecovTPK { get; set; }

    [Parameter("Bar-Close Take-Profit", DefaultValue = YesNo.Not_Selected, Group = "Take-Profit",
               Description = "Yes: no take-profit orders; a trade is closed when a one-minute candle closes at or past its target (strict, no wick fills).\n\nNo: take-profit orders at the broker (or the bot's own targets, see 'Take-Profit Mode').")]
    public YesNo UseBarCloseTakeProfitSetting { get; set; }
    private bool UseBarCloseTakeProfit;

    [Parameter("Take-Profit Mode", DefaultValue = TakeProfitModeOption.Not_Selected, Group = "Take-Profit",
               Description = "HOW A TRADE TAKES ITS PROFIT.\n\nAt_The_Target_By_The_Broker: the take-profit is an order at the broker; it closes the trade the moment the price reaches the target.\n\nHold_Past_Target: the bot keeps each target itself. When the price first reaches it, the bot moves the stop-loss to the target, cancels the waiting recovery, and closes the trade at the next minute's first price, so a price that keeps going adds to the profit. It needs the bot running the whole session. Not used together with Spread-Aware Pricing or Bar-Close Take-Profit.")]
    public TakeProfitModeOption TakeProfitMode { get; set; }

    // --- Spread-aware pricing: judging prices the way a one-minute backtest does ---
    [Parameter("Spread-Aware Pricing", DefaultValue = YesNo.Not_Selected, Group = "Spread-Aware Pricing",
               Description = "Used only with Entry Mode = Price_Check.\n\nNo: the bot and the broker use the real ask.\n\nYes: the bot judges every price the ask decides - the buy entries, the sells' stop-losses and take-profits, the recovery's buy entry - on the bid + 'One-Minute Backtest Spread', the way a one-minute backtest does, and acts at market. The broker keeps safety orders 'Spread-Aware Safety Distance' further away, for when the bot is not running. Each trade then pays the real spread once.")]
    public YesNo SpreadAwareSetting { get; set; }
    private bool SpreadAware;

    [Parameter("One-Minute Backtest Spread (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Spread-Aware Pricing",
               Description = "The spread of the one-minute backtests to imitate (used only with Spread-Aware Pricing = Yes): the bot's 'one-minute ask' = the bid + this.")]
    public double OneMinuteSpread { get; set; }

    [Parameter("Spread-Aware Safety Distance (price units)", DefaultValue = 0.0, MinValue = 0, Group = "Spread-Aware Pricing",
               Description = "How much further away than the bot's own levels the broker's safety orders sit - the sells' stop-losses and the waiting recovery buy stops (used only with Spread-Aware Pricing = Yes, once the bot has seen a spread other than the one-minute one). They act only if the bot is not running, or if the price or the spread jumps past them.")]
    public double SapSafety { get; set; }

    [Parameter("Sell Take-Profit Counts An Exact Touch", DefaultValue = YesNo.Not_Selected, Group = "Take-Profit",
               Description = "Yes: every sell's take-profit is moved up a tenth of a tick, so a touch exactly at it counts (cTrader works out the ask in binary arithmetic, so an exact touch can land a hair above the level).\n\nNo: the take-profit stays exactly at its level.")]
    public YesNo SellTPExactTouchSetting { get; set; }
    private bool SellTPExactTouch;

    // --- Session times, in the bot's time zone (Eastern European Time) ---
    [Parameter("Zone Start Hour", DefaultValue = 0, MinValue = 0, MaxValue = 23, Group = "Session (Eastern European Time)",
               Description = "The hour of the zone's first one-minute candle, in the bot's time zone (Eastern European Time). The zone = the highest high and the lowest low of the one-minute candles from Zone Start to Zone End.")]
    public int ZoneStartHour { get; set; }

    [Parameter("Zone Start Minute", DefaultValue = 0, MinValue = 0, MaxValue = 59, Group = "Session (Eastern European Time)",
               Description = "The minute of the zone's first one-minute candle (0-59).")]
    public int ZoneStartMin { get; set; }

    [Parameter("Zone End Hour", DefaultValue = 0, MinValue = 0, MaxValue = 23, Group = "Session (Eastern European Time)",
               Description = "The hour of the zone's last one-minute candle.")]
    public int ZoneEndHour { get; set; }

    [Parameter("Zone End Minute", DefaultValue = 0, MinValue = 0, MaxValue = 59, Group = "Session (Eastern European Time)",
               Description = "The minute of the zone's last one-minute candle (0-59); that whole candle is part of the zone.")]
    public int ZoneEndMin { get; set; }

    [Parameter("Order Placement Hour", DefaultValue = 0, MinValue = 0, MaxValue = 23, Group = "Session (Eastern European Time)",
               Description = "The hour the normal entry starts: the two stop orders go in, or with Entry Mode = Candle_Close or Price_Check the bot starts watching the price. It starts at the first price at or after Order Placement Hour:Minute, at most 4 minutes later.")]
    public int PlaceHour { get; set; }

    [Parameter("Order Placement Minute", DefaultValue = 0, MinValue = 0, MaxValue = 59, Group = "Session (Eastern European Time)",
               Description = "The minute the normal entry starts (0-59).")]
    public int PlaceMinute { get; set; }

    [Parameter("Session Close Hour", DefaultValue = 0, MinValue = 0, MaxValue = 23, Group = "Session (Eastern European Time)",
               Description = "The hour of the session close: the bot closes its open trades and cancels its waiting orders.")]
    public int CloseHour { get; set; }

    [Parameter("Session Close Minute", DefaultValue = 0, MinValue = 0, MaxValue = 59, Group = "Session (Eastern European Time)",
               Description = "The minute of the session close (0-59).")]
    public int CloseMinute { get; set; }

    [Parameter("Bar Timestamps Are UTC", DefaultValue = BarTimestampOption.Not_Selected, Group = "Session (Eastern European Time)",
               Description = "No: the broker's candle times are already Eastern European Time.\n\nYes: the candle times are UTC and the bot shifts them; choose Yes only if the zone looks shifted by two or three hours.")]
    public BarTimestampOption BarsInUTC { get; set; }

    private bool DRulesDecide(string day) => DaysSource == TradingDaysSource.D_Rules;

    // --- How the normal trade enters ---
    [Parameter("Entry Mode", DefaultValue = EntryModeOption.Not_Selected, Group = "Entry Mode",
               Description = "HOW THE NORMAL TRADE ENTERS.\n\nStop_Order: at the order time two stop orders wait at the entry levels; the broker fills one when the price touches it.\n\nCandle_Close: no stop orders; the bot waits for a candle of 'Confirmation Candle Timeframe' to close at or past an entry level, then enters at market.\n\nPrice_Check: no stop orders; the bot enters at market at the first price it sees at or past an entry level.")]
    public EntryModeOption EntryMode { get; set; }

    [Parameter("Entry Check Timing", DefaultValue = EntryCheckTimingOption.Not_Selected, Group = "Entry Mode",
               Description = "WHEN THE ENTRY CHECK LOOKS AT THE PRICE (Entry Mode = Price_Check).\n\nEvery_Price: every price the bot receives.\n\nFirst_Price_Of_Each_Minute: only the first price of each minute, the way a one-minute backtest shows the prices; a quick poke through a level that is back inside before the next minute opens no trade.")]
    public EntryCheckTimingOption EntryCheckTiming { get; set; }

    [Parameter("Stop-Loss And Take-Profit Measured From", DefaultValue = StopTargetBase.Not_Selected, Group = "Entry Mode",
               Description = "WHAT THE NORMAL TRADE'S STOP-LOSS AND TAKE-PROFIT ARE MEASURED FROM.\n\nZone_Prices: the prices worked out from the zone at the order time.\n\nThe_Fill: the price the trade really filled at (each distance in whole pips).")]
    public StopTargetBase StopTargetFrom { get; set; }

    // --- Candle-close entries ---
    [Parameter("Require Candle Close Past Entry", DefaultValue = YesNo.Not_Selected, Group = "Entry Confirmation",
               Description = "The older switch for candle-close entries: Yes = the same as Entry Mode = Candle_Close. With Entry Mode = Price_Check it is turned off for the run, and the Log says so.")]
    public YesNo UseBarCloseConfirmSetting { get; set; }
    private bool UseBarCloseConfirm;

    [Parameter("Confirmation Candle Timeframe", DefaultValue = ConfirmationTimeframeOption.Not_Selected, Group = "Entry Confirmation",
               Description = "The candle whose close must be at or past the entry level (candle-close entries only).")]
    public ConfirmationTimeframeOption ConfirmTimeFrameSetting { get; set; }
    private TimeFrame ConfirmTimeFrame;

    // --- Older options, kept for compatibility ---
    [Parameter("Allow Position Carry-Over", DefaultValue = YesNo.Not_Selected, Group = "Advanced",
               Description = "Yes: if a day ends without its session close being reached (an early market close), its open trades are kept into the next day and watched.\n\nNo: anything left is closed at the next day's first price.")]
    public YesNo AllowCarryOverSetting { get; set; }
    private bool AllowCarryOver;

    [Parameter("Close Only This Bot's Own Trades", DefaultValue = YesNo.Not_Selected, Group = "Advanced",
               Description = "WHICH TRADES THE BOT'S CLOSING STEPS TOUCH - at the session close, at the start of a new day, in the safety net after the session close and when the bot is stopped.\n\nYes: only this bot's own trades and orders (their labels start with the bot's own prefix); any other trade or order on the same symbol in the account - another bot's or your own - is left alone.\n\nNo: every open trade is closed and every waiting order is cancelled on this symbol in the account, whoever placed them.\n\nIn a backtest, where the bot trades alone, both give the same trades.")]
    public YesNo OwnOnlySetting { get; set; }
    private bool OwnOnly;

    [Parameter("Recovery Placement Mode", DefaultValue = RecoveryPlacementOption.Not_Selected, Group = "Advanced",
               Description = "WHEN THE RECOVERY ORDER IS PLACED (Entry Mode = Stop_Order; with Price_Check or Candle_Close it is placed right after the entry in every mode).\n\nDeferred: after the normal trade has filled.\n\nPre_Placed: at the order time, before the normal trade fills.\n\nPrice_Comparison: deferred, and when the normal trade closes, the closing price is compared with its stop-loss.")]
    public RecoveryPlacementOption RecoveryModeSetting { get; set; }
    private int RecoveryMode;

    [Parameter("Force Recovery Entry On Normal Stop-Loss", DefaultValue = YesNo.Not_Selected, Group = "Advanced",
               Description = "Yes: when the normal trade closes, the waiting recovery is always kept, whatever the reason the normal trade closed (it can give extra recoveries after a take-profit).\n\nNo: the recovery is kept only after a stop-out.")]
    public YesNo ForceRecoveryOnSLSetting { get; set; }
    private bool ForceRecoveryOnSL;

    [Parameter("Recovery On Live Price Check", DefaultValue = YesNo.Not_Selected, Group = "Advanced",
               Description = "Yes: when the normal trade closes, the recovery is kept if the live price is nearer the normal trade's stop-loss than its take-profit.\n\nNo: the trade history decides (a net loss keeps the recovery).")]
    public YesNo RecoveryOnNetLossSetting { get; set; }
    private bool RecoveryOnNetLoss;

    // --- Recovery orders larger than the broker's largest order ---
    [Parameter("Max Recovery Lots Per Order (0 = no split)", DefaultValue = 0.0, MinValue = 0, Group = "Recovery",
               Description = "The largest single recovery order in lots; decimals allowed. A larger recovery is split into several orders at the same price (see 'Recovery Size Above The Broker's Largest Order'). 0 = never split. Check the broker's largest order size for the symbol.")]
    public double MaxRecovLots { get; set; }

    [Parameter("Recovery Size Above The Broker's Largest Order", DefaultValue = RecoverySizeOption.Not_Selected, Group = "Recovery",
               Description = "WHAT HAPPENS WHEN THE RECOVERY IS BIGGER THAN THE BROKER'S LARGEST ORDER.\n\nFull_Size_Split_Into_Orders: the recovery keeps its full size, and 'Max Recovery Lots Per Order' splits it into orders the broker accepts, at the same price.\n\nCapped_At_The_Largest_Order: the recovery is capped at the broker's largest order and never split.")]
    public RecoverySizeOption RecovSize { get; set; }

    [Parameter("Second Recovery Leg Take-Profit", DefaultValue = SecondLegTPOption.Not_Selected, Group = "Recovery",
               Description = "WHEN THE SECOND ORDER OF A SPLIT RECOVERY MAY TAKE ITS PROFIT.\n\nSame_As_First_Leg: both get the same take-profit at once.\n\nAfter_First_Leg_Closes: the second order gets no take-profit until the first has closed at its take-profit; then it is closed at market if the price is already at or past the target, or it gets its take-profit.")]
    public SecondLegTPOption SecondLegTP { get; set; }

    [Parameter("Split Recovery: Order Placed First", DefaultValue = SplitOrderOption.Not_Selected, Group = "Recovery",
               Description = "WHICH ORDER OF A SPLIT RECOVERY IS PLACED FIRST.\n\nLargest_First: the largest order first, then the rest.\n\nRest_First_So_Largest_Fills_First: the rest first; when the price reaches both at the same moment, cTrader fills the order placed later first, so the largest fills first.")]
    public SplitOrderOption SplitOrder { get; set; }

    [Parameter("Recovery ID Tracking", DefaultValue = YesNo.Not_Selected, Group = "Recovery",
               Description = "Yes: when the normal trade closes, the bot looks it up in the trade history by its position number to decide whether it was stopped out (the recovery stays) or took its profit (the recovery is cancelled).\n\nNo: the other checks decide.")]
    public YesNo RecoveryIdTrackingSetting { get; set; }
    private bool RecoveryIdTracking;

    [Parameter("Slippage Recovery Mode", DefaultValue = SlippageRecoveryOption.Not_Selected, Group = "Recovery",
               Description = "Standard: the recovery's take-profit is not changed after its fill.\n\nFixed_Ratio: if a recovery fills at a worse price than planned, its take-profit is moved so it keeps the take-profit factor's share of the stop distance.\n\nFlex_Ratio: kept for compatibility; it changes nothing.")]
    public SlippageRecoveryOption SlippageRecoveryModeSetting { get; set; }
    private int SlippageRecoveryMode;

    [Parameter("Early-Close Dates (yyyy-MM-dd; separated by ;)", DefaultValue = "", Group = "Advanced",
               Description = "Dates on whose first price anything carried over from the day before is closed, as if that day had reached its session close. May stay empty.")]
    public string ExceptionDatesParam { get; set; }

    private int PriceDPs => Symbol.Digits;

    private int _zoneStartTotalMin;
    private int _zoneEndTotalMin;
    private int _placeTotalMin;
    private int _closeTotalMin;
    private int _backstopTotalMin;

    private const string LBL_BUY   = "GIRB2_BUY";
    private const string LBL_SELL  = "GIRB2_SELL";
    private const string LBL_RBUY   = "GIRB2_RBUY";
    private const string LBL_RSELL  = "GIRB2_RSELL";

    private const string LBL_RBUY2  = "GIRB2_RBUY2";
    private const string LBL_RSELL2 = "GIRB2_RSELL2";

    private enum State { Idle, WaitingFill, NormOpen, RecovOpen, Done }
    private State  _state     = State.Idle;
    private string _todayKey  = "";
    private bool   _placed    = false;
    private bool   _had22     = false;
    private bool   _carryOver = false;
    private bool   _skipLoggedToday = false;
    private bool   _dRulesCheckedToday = false;
    private bool   _dRulesSkipToday    = false;
    private double _peakBalance        = 0;
    private DateTime _lastEntryCheckMinute = DateTime.MinValue;
    private readonly List<string> _marginWarnDays = new List<string>();
    private readonly Dictionary<long, double>   _holdTarget  = new Dictionary<long, double>();
    private readonly Dictionary<long, DateTime> _holdReached = new Dictionary<long, DateTime>();
    private readonly Dictionary<string, double> _holdPendingTPPips = new Dictionary<string, double>();
    private int _holdReachedCount = 0, _holdClosedNextMinute = 0, _holdClosedAtOnce = 0;
    private bool HoldMode => TakeProfitMode == TakeProfitModeOption.Hold_Past_Target && !UseBarCloseTakeProfit && !SAP;
    private bool SAP => SpreadAware && PriceCheckEntry;
    private double OneMinAsk => SAP ? Symbol.Bid + OneMinuteSpread : Symbol.Ask;
    private double SapDelta => SAP ? Math.Round(Symbol.Ask - Symbol.Bid - OneMinuteSpread, Symbol.Digits) : 0;
    private double SapSafetyNow => SAP && _sapRealSpreadSeen ? SapSafety : 0;
    private bool _sapRealSpreadSeen = false;
    private readonly Dictionary<long, double> _sapSellSL   = new Dictionary<long, double>();
    private readonly Dictionary<long, double> _sapBuyEntry = new Dictionary<long, double>();
    private int _sapTPCloses = 0, _sapSLCloses = 0, _sapRecovBought = 0, _sapRecovFailed = 0;
    private readonly Dictionary<long, double> _sapPaid = new Dictionary<long, double>();
    private readonly HashSet<long> _sapBuySeen = new HashSet<long>();
    private double _normUnits = 0;
    private string _normDir   = "";

    private double _recovUnits = 0;
    private double _recovSLDist = 0;
    private double _rSellEntry = 0, _rSellSL = 0, _rSellTP = 0;
    private double _rBuyEntry  = 0, _rBuySL  = 0, _rBuyTP  = 0;
    private int    _lastM1Count = 0;

    private long   _normPositionId = 0L;

    private HashSet<long>   _carryOverStopIds = new HashSet<long>();
    private HashSet<long>   _carryOverPositionIds = new HashSet<long>();
    private readonly Dictionary<long, double> _tpMovedFrom = new Dictionary<long, double>();
    private HashSet<string> _exceptionDates;

    private Bars _confirmBars;
    private int  _prevConfirmBarCount = 0;

    private Bars _zoneBars;

    private double _normBuyEntry, _normSellEntry;
    private double _normBuySL,    _normSellSL;
    private double _normBuyTP,    _normSellTP;
    private bool   _dayPlaceBuy,  _dayPlaceSell;

    private double _pcBuyLevel, _pcSellLevel;
    private double _fillStopDist, _fillRecovDist;
    private double _fillStopPips, _fillTPPips;
    private double _fillRecovStopPips, _fillRecovTPPips;
    private double _secondLegTPDist = 0;
    private double _secondLegTP     = 0;
    private bool PriceCheckEntry => EntryMode == EntryModeOption.Price_Check;
    private bool FillStops       => StopTargetFrom == StopTargetBase.The_Fill;
    private bool SecondLegWaits  => SecondLegTP == SecondLegTPOption.After_First_Leg_Closes;

    // IsOwn - true for a trade or order with one of this bot's own labels (used when 'Close Only This
    // Bot's Own Trades' = Yes).
    private bool IsOwn(string label)
    {
        return label == LBL_BUY || label == LBL_SELL || label == LBL_RBUY || label == LBL_RSELL || label == LBL_RBUY2 || label == LBL_RSELL2;
    }

    private bool HasOpen(string lbl = null)
    {
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && (lbl == null ? !OwnOnly || IsOwn(p.Label) : p.Label == lbl))
                return true;
        return false;
    }
    private bool HasPending(string lbl = null)
    {
        foreach (var o in PendingOrders)
            if (o.SymbolName == SymbolName && (lbl == null || o.Label == lbl))
                return true;
        return false;
    }
    private void CancelLabel(string lbl)
    {
        var list = new List<PendingOrder>();
        foreach (var o in PendingOrders)
            if (o.SymbolName == SymbolName && o.Label == lbl) list.Add(o);
        foreach (var o in list) CancelPendingOrder(o);
    }
    private void CloseLabel(string lbl)
    {
        var list = new List<Position>();
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && p.Label == lbl) list.Add(p);
        foreach (var p in list)
        {
            Print("CloseLabel({0}) — closing orphaned position at {1:F2}", lbl, p.EntryPrice);
            ClosePosition(p);
        }
    }

    private bool NormalWasStoppedOut()
    {
        for (int i = History.Count - 1; i >= Math.Max(0, History.Count - 10); i--)
        {
            var h = History[i];
            if (h.SymbolName != SymbolName) continue;
            if (h.Label != LBL_BUY && h.Label != LBL_SELL) continue;

            if (RecoveryMode == 2)
            {
                double slPrice = (h.Label == LBL_BUY) ? _normBuySL  : _normSellSL;
                double tpPrice = (h.Label == LBL_BUY) ? _normBuyTP  : _normSellTP;
                double distSL  = Math.Abs(h.ClosingPrice - slPrice);
                double distTP  = Math.Abs(h.ClosingPrice - tpPrice);
                return distSL < distTP;
            }

            return OneMinNet(h) < 0;
        }
        return false;
    }

    private bool StoppedOutByPrice()
    {
        for (int i = History.Count - 1; i >= Math.Max(0, History.Count - 10); i--)
        {
            var h = History[i];
            if (h.SymbolName != SymbolName) continue;
            if (h.Label != LBL_BUY && h.Label != LBL_SELL) continue;
            double slPrice = (h.Label == LBL_BUY) ? _normBuySL : _normSellSL;
            double tpPrice = (h.Label == LBL_BUY) ? _normBuyTP : _normSellTP;
            return Math.Abs(h.ClosingPrice - slPrice) < Math.Abs(h.ClosingPrice - tpPrice);
        }
        return false;
    }

    private bool StoppedOutByLivePrice()
    {
        if (_normDir == "") return false;
        double slPrice = (_normDir == "BUY") ? _normBuySL : _normSellSL;
        double tpPrice = (_normDir == "BUY") ? _normBuyTP : _normSellTP;
        double livePrice = (_normDir == "BUY") ? Symbol.Bid : Symbol.Ask;
        return Math.Abs(livePrice - slPrice) < Math.Abs(livePrice - tpPrice);
    }

    private bool TodayHasOpen(string lbl)
    {
        foreach (var p in Positions)
        {
            if (p.SymbolName != SymbolName) continue;

            if (p.Label != lbl) continue;

            if (_carryOverPositionIds.Contains(p.Id)) continue;

            return true;
        }
        return false;
    }

    private int NormClosedAtSLById()
    {
        if (_normPositionId == 0L) return 0;

        int start = History.Count - 1;
        int stop  = Math.Max(0, History.Count - 30);
        for (int i = start; i >= stop; i--)
        {
            var h = History[i];

            if (h.PositionId != _normPositionId) continue;

            return (OneMinNet(h) < 0) ? 1 : -1;
        }

        return 0;
    }

    private void CancelAllPending()
    {
        var list = new List<PendingOrder>();
        foreach (var o in PendingOrders)
            if (o.SymbolName == SymbolName && (!OwnOnly || IsOwn(o.Label))) list.Add(o);
        foreach (var o in list) CancelPendingOrder(o);
    }
    private void CloseAll()
    {
        var list = new List<Position>();
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && (!OwnOnly || IsOwn(p.Label))) list.Add(p);
        foreach (var p in list) ClosePosition(p);
    }

    private double RoundToTick(double v)
    {
        double t = Symbol.TickSize > 0 ? Symbol.TickSize : Math.Pow(10, -Symbol.Digits);
        double r = Math.Round(Math.Round(v / t) * t, Symbol.Digits);
        return Math.Max(r, Math.Round(t, Symbol.Digits));
    }

    // ReadPublicSettings - runs first at start-up. It checks every number and turns the choices into the
    // values the bot works with. While any choice is Not_Selected or any number is not valid, the bot does
    // not start and the Log lists each one.
    private bool ReadPublicSettings()
    {
        var missing = new List<string>();
        var invalid = new List<string>();
        if (DaysSource == TradingDaysSource.Not_Selected) missing.Add("Trading Days");
        if (D1OnSetting == YesNo.Not_Selected) missing.Add("D1: Night Range Rule"); else D1On = D1OnSetting == YesNo.Yes;
        if (D1Unit == NightRangeUnit.Not_Selected) missing.Add("D1: Night Range Unit");
        if (!(D1MaxUsd >= 0)) invalid.Add("D1: Max Night Range (price units) must be 0 or more");
        if (!(D1MaxPct >= 0)) invalid.Add("D1: Max Night Range (% of price) must be 0 or more");
        if (D2OnSetting == YesNo.Not_Selected) missing.Add("D2: Skip Listed Dates"); else D2On = D2OnSetting == YesNo.Yes;
        if (!(NormRisk > 0)) invalid.Add("Normal Risk (loss if a normal trade hits its stop-loss) must be above 0");
        if (RiskCurrency == RiskCurrencyOption.Not_Selected) missing.Add("Normal Risk Currency");
        if (RiskMode == RiskModeOption.Not_Selected) missing.Add("Risk Mode");
        if (!(RiskPctOfPeak >= 0 && RiskPctOfPeak <= 100)) invalid.Add("Risk % Of The Highest Balance must be from 0 to 100");
        if (!(PeakStart >= 0)) invalid.Add("Highest Balance To Start From must be 0 or more");
        if (SizeRounding == SizeRoundingOption.Not_Selected) missing.Add("Size Rounding");
        if (!(RecovMultiplier >= 1)) invalid.Add("Recovery Multiplier (x the normal size) must be a whole number, 1 or more");
        if (!(MaxLots >= 0)) invalid.Add("Max Normal Lots Per Trade (0 = no cap) must be 0 or more");
        if (MarginWarningSetting == YesNo.Not_Selected) missing.Add("Margin Warning In The Log"); else MarginWarning = MarginWarningSetting == YesNo.Yes;
        if (!(NormEntryOffset >= 0)) invalid.Add("Normal Entry Offset (price units) must be 0 or more");
        if (!(NormSLOffset >= 0)) invalid.Add("Normal Stop-Loss Offset (price units) must be 0 or more");
        if (!(RecovEntryOffset >= 0)) invalid.Add("Recovery Entry Offset (price units) must be 0 or more");
        if (!(RecovSLOffset >= 0)) invalid.Add("Recovery Stop-Loss Offset (price units) must be 0 or more");
        if (NormEntryType == OffsetMode.Not_Selected) missing.Add("Normal Entry Offset Type");
        if (!(NormEntryPct >= 0)) invalid.Add("Normal Entry Offset (% of the zone range) must be 0 or more");
        if (NormSLType == OffsetMode.Not_Selected) missing.Add("Normal Stop-Loss Offset Type");
        if (!(NormSLPct >= 0)) invalid.Add("Normal Stop-Loss Offset (% of the zone range) must be 0 or more");
        if (RecovEntryType == OffsetMode.Not_Selected) missing.Add("Recovery Entry Offset Type");
        if (!(RecovEntryPct >= 0)) invalid.Add("Recovery Entry Offset (% of the zone range) must be 0 or more");
        if (RecovSLType == OffsetMode.Not_Selected) missing.Add("Recovery Stop-Loss Offset Type");
        if (!(RecovSLPct >= 0)) invalid.Add("Recovery Stop-Loss Offset (% of the zone range) must be 0 or more");
        if (RecovEntryMode == RecoveryEntryOption.Not_Selected) missing.Add("Recovery Entry Price");
        if (!(NormTPK > 0)) invalid.Add("Normal Take-Profit Factor (x the stop distance) must be above 0");
        if (!(RecovTPK > 0)) invalid.Add("Recovery Take-Profit Factor (x the stop distance) must be above 0");
        if (UseBarCloseTakeProfitSetting == YesNo.Not_Selected) missing.Add("Bar-Close Take-Profit"); else UseBarCloseTakeProfit = UseBarCloseTakeProfitSetting == YesNo.Yes;
        if (TakeProfitMode == TakeProfitModeOption.Not_Selected) missing.Add("Take-Profit Mode");
        if (SpreadAwareSetting == YesNo.Not_Selected) missing.Add("Spread-Aware Pricing"); else SpreadAware = SpreadAwareSetting == YesNo.Yes;
        if (!(OneMinuteSpread >= 0)) invalid.Add("One-Minute Backtest Spread (price units) must be 0 or more");
        if (!(SapSafety >= 0)) invalid.Add("Spread-Aware Safety Distance (price units) must be 0 or more");
        if (SellTPExactTouchSetting == YesNo.Not_Selected) missing.Add("Sell Take-Profit Counts An Exact Touch"); else SellTPExactTouch = SellTPExactTouchSetting == YesNo.Yes;
        if (!(ZoneStartHour >= 0 && ZoneStartHour <= 23)) invalid.Add("Zone Start Hour must be a whole number from 0 to 23");
        if (!(ZoneStartMin >= 0 && ZoneStartMin <= 59)) invalid.Add("Zone Start Minute must be a whole number from 0 to 59");
        if (!(ZoneEndHour >= 0 && ZoneEndHour <= 23)) invalid.Add("Zone End Hour must be a whole number from 0 to 23");
        if (!(ZoneEndMin >= 0 && ZoneEndMin <= 59)) invalid.Add("Zone End Minute must be a whole number from 0 to 59");
        if (!(PlaceHour >= 0 && PlaceHour <= 23)) invalid.Add("Order Placement Hour must be a whole number from 0 to 23");
        if (!(PlaceMinute >= 0 && PlaceMinute <= 59)) invalid.Add("Order Placement Minute must be a whole number from 0 to 59");
        if (!(CloseHour >= 0 && CloseHour <= 23)) invalid.Add("Session Close Hour must be a whole number from 0 to 23");
        if (!(CloseMinute >= 0 && CloseMinute <= 59)) invalid.Add("Session Close Minute must be a whole number from 0 to 59");
        if (BarsInUTC == BarTimestampOption.Not_Selected) missing.Add("Bar Timestamps Are UTC");
        if (EntryMode == EntryModeOption.Not_Selected) missing.Add("Entry Mode");
        if (EntryCheckTiming == EntryCheckTimingOption.Not_Selected) missing.Add("Entry Check Timing");
        if (StopTargetFrom == StopTargetBase.Not_Selected) missing.Add("Stop-Loss And Take-Profit Measured From");
        if (UseBarCloseConfirmSetting == YesNo.Not_Selected) missing.Add("Require Candle Close Past Entry"); else UseBarCloseConfirm = UseBarCloseConfirmSetting == YesNo.Yes;
        switch (ConfirmTimeFrameSetting)
        {
            case ConfirmationTimeframeOption.Minute: ConfirmTimeFrame = TimeFrame.Minute; break;
            case ConfirmationTimeframeOption.Minute5: ConfirmTimeFrame = TimeFrame.Minute5; break;
            case ConfirmationTimeframeOption.Minute15: ConfirmTimeFrame = TimeFrame.Minute15; break;
            case ConfirmationTimeframeOption.Minute30: ConfirmTimeFrame = TimeFrame.Minute30; break;
            case ConfirmationTimeframeOption.Hour: ConfirmTimeFrame = TimeFrame.Hour; break;
            case ConfirmationTimeframeOption.Hour4: ConfirmTimeFrame = TimeFrame.Hour4; break;
            case ConfirmationTimeframeOption.Daily: ConfirmTimeFrame = TimeFrame.Daily; break;
            default: missing.Add("Confirmation Candle Timeframe"); break;
        }
        if (AllowCarryOverSetting == YesNo.Not_Selected) missing.Add("Allow Position Carry-Over"); else AllowCarryOver = AllowCarryOverSetting == YesNo.Yes;
        if (OwnOnlySetting == YesNo.Not_Selected) missing.Add("Close Only This Bot's Own Trades"); else OwnOnly = OwnOnlySetting == YesNo.Yes;
        if (RecoveryModeSetting == RecoveryPlacementOption.Not_Selected) missing.Add("Recovery Placement Mode"); else RecoveryMode = (int)RecoveryModeSetting - 1;
        if (ForceRecoveryOnSLSetting == YesNo.Not_Selected) missing.Add("Force Recovery Entry On Normal Stop-Loss"); else ForceRecoveryOnSL = ForceRecoveryOnSLSetting == YesNo.Yes;
        if (RecoveryOnNetLossSetting == YesNo.Not_Selected) missing.Add("Recovery On Live Price Check"); else RecoveryOnNetLoss = RecoveryOnNetLossSetting == YesNo.Yes;
        if (!(MaxRecovLots >= 0)) invalid.Add("Max Recovery Lots Per Order (0 = no split) must be 0 or more");
        if (RecovSize == RecoverySizeOption.Not_Selected) missing.Add("Recovery Size Above The Broker's Largest Order");
        if (SecondLegTP == SecondLegTPOption.Not_Selected) missing.Add("Second Recovery Leg Take-Profit");
        if (SplitOrder == SplitOrderOption.Not_Selected) missing.Add("Split Recovery: Order Placed First");
        if (RecoveryIdTrackingSetting == YesNo.Not_Selected) missing.Add("Recovery ID Tracking"); else RecoveryIdTracking = RecoveryIdTrackingSetting == YesNo.Yes;
        if (SlippageRecoveryModeSetting == SlippageRecoveryOption.Not_Selected) missing.Add("Slippage Recovery Mode"); else SlippageRecoveryMode = (int)SlippageRecoveryModeSetting - 1;
        if (RiskMode == RiskModeOption.Exponential_Pct_Of_Highest_Balance && !(RiskPctOfPeak > 0))
            invalid.Add("Risk % Of The Highest Balance must be above 0 with Risk Mode = Exponential_Pct_Of_Highest_Balance");
        _d2Days.Clear();
        if (!string.IsNullOrWhiteSpace(D2Dates))
            foreach (var s in D2Dates.Split(';'))
            {
                DateTime day;
                if (string.IsNullOrWhiteSpace(s)) continue;
                if (DateTime.TryParseExact(s.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
                    _d2Days.Add(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
                else invalid.Add("D2: Dates - '" + s.Trim() + "' is not a date written yyyy-MM-dd");
            }
        if (missing.Count == 0 && invalid.Count == 0)
        {
            if (DaysSource == TradingDaysSource.D_Rules && D1On && ((D1Unit != NightRangeUnit.Percent_Of_Price && D1MaxUsd == 0) || (D1Unit != NightRangeUnit.Dollars && D1MaxPct == 0)))
                Print("{0} - NOTE: D1 is on with a limit of 0 - every day whose night moved at all is skipped.", BotVersion);
            return true;
        }
        Print("{0} - NOT STARTED: the settings of this public variant start empty on purpose and must be filled in first.", BotVersion);
        if (missing.Count > 0) Print("  Not selected ({0}): {1}", missing.Count, string.Join(" | ", missing));
        foreach (var s in invalid) Print("  Not valid: {0}", s);
        return false;
    }

    // OnStart - runs once when the bot starts: reads the settings, works out the session times in minutes, stops
    // with a clear Log line if the settings cannot work together, and prints the configuration and every setting.
    protected override void OnStart()
    {
        if (!ReadPublicSettings()) { Stop(); return; }
        _exceptionDates = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(ExceptionDatesParam))
            foreach (var s in ExceptionDatesParam.Split(';'))
                if (!string.IsNullOrWhiteSpace(s)) _exceptionDates.Add(s.Trim());

        _zoneStartTotalMin = ZoneStartHour * 60 + ZoneStartMin;
        _zoneEndTotalMin   = ZoneEndHour   * 60 + ZoneEndMin;
        _placeTotalMin     = PlaceHour     * 60 + PlaceMinute;
        _closeTotalMin     = CloseHour     * 60 + CloseMinute;
        _backstopTotalMin  = _closeTotalMin + 50;

        double normTotalBuf  = NormEntryOffset  + NormSLOffset;
        double recovTotalBuf = RecovEntryOffset + RecovSLOffset;

        Print("{0} — CONFIGURATION:", BotVersion);
        try { Print("  cTrader version: {0}", Application.Version); }
        catch (Exception e) { Print("  cTrader version: not available ({0})", e.Message); }
        Print("  Server.Time = {0} (EET reference)", Server.Time);
        Print("  BarsInUTC = {0} → EET offset applied to bar times: +{1}h",
              BarsInUTC, BarsInUTC == BarTimestampOption.Yes ? EETHoursOffset() : 0);
        Print("  Session (EET): Zone {0:D2}:{1:D2}–{2:D2}:{3:D2}  Place {4:D2}:{5:D2}  Close {6:D2}:{7:D2}",
              ZoneStartHour, ZoneStartMin, ZoneEndHour, ZoneEndMin,
              PlaceHour, PlaceMinute, CloseHour, CloseMinute);
        if (_zoneEndTotalMin < _zoneStartTotalMin)
        {
            Print("  STOPPING: the zone end {0:D2}:{1:D2} is before the zone start {2:D2}:{3:D2} - check the Session settings.",
                  ZoneEndHour, ZoneEndMin, ZoneStartHour, ZoneStartMin);
            Stop();
            return;
        }
        if (_placeTotalMin + 4 >= _closeTotalMin)
        {
            Print("  STOPPING: the orders would go in at {0:D2}:{1:D2}, within 4 minutes of (or after) the session close {2:D2}:{3:D2} - check the Session settings.",
                  PlaceHour, PlaceMinute, CloseHour, CloseMinute);
            Stop();
            return;
        }
        if (_zoneEndTotalMin >= _placeTotalMin)
            Print("  NOTE: the zone's last minute {0:D2}:{1:D2} is not before the order time {2:D2}:{3:D2}. When the orders go in, the zone holds only the bars that have started by then, and the {2:D2}:{3:D2} bar is only seconds old. For a complete zone, end it one minute before the order time.",
                  ZoneEndHour, ZoneEndMin, PlaceHour, PlaceMinute);
        if (EntryMode == EntryModeOption.Price_Check && UseBarCloseConfirm)
        {
            UseBarCloseConfirm = false;
            Print("  NOTE: Entry Mode = Price_Check - 'Require Candle Close Past Entry' was true and is switched off for this run, so the entries are price checks. The list of all settings below shows it as False.");
        }
        if (EntryMode == EntryModeOption.Candle_Close && !UseBarCloseConfirm)
        {
            UseBarCloseConfirm = true;
            Print("  NOTE: Entry Mode = Candle_Close - 'Require Candle Close Past Entry' is switched on for this run (the list of all settings below shows it as True).");
        }
        if (AnyPctOffset)
        {
            Print("  Offsets (each on its own): normal entry {0} | normal SL {1} | recovery entry {2} | recovery SL {3}",
                  OffsetText(NormEntryType, NormEntryOffset, NormEntryPct), OffsetText(NormSLType, NormSLOffset, NormSLPct),
                  OffsetText(RecovEntryType, RecovEntryOffset, RecovEntryPct), OffsetText(RecovSLType, RecovSLOffset, RecovSLPct));
            Print("  Normal:   TPK={0}   Recovery: TPK={1}  Mult={2}x", NormTPK, RecovTPK, RecovMultiplier);
        }
        else
        {
            Print("  Normal:   Entry±{0}  SL±{1}  buffer={2}  TPK={3}",
                  NormEntryOffset, NormSLOffset, normTotalBuf, NormTPK);
            Print("  Recovery: Entry±{0}  SL±{1}  buffer={2}  TPK={3}  Mult={4}x",
                  RecovEntryOffset, RecovSLOffset, recovTotalBuf, RecovTPK, RecovMultiplier);
        }
        Print("  Rounding: {0} decimals (the symbol's own)", Symbol.Digits);
        if (RiskCurrency == RiskCurrencyOption.US_Dollars)
        {
            Print("  Risk: {0} USD per normal trade, whatever the account currency (units = risk / stop distance)  |  MaxLots: {1}  |  Size rounding: {2}",
                  NormRisk, MaxLots > 0 ? MaxLots.ToString(CultureInfo.InvariantCulture) : "uncapped", SizeRounding);
            if (!SymbolName.ToUpperInvariant().EndsWith("USD"))
                Print("  NOTE: Normal Risk Currency = US_Dollars assumes the symbol's prices are in USD. {0} does not end in USD - check that its prices are in USD, otherwise use Account_Currency.", SymbolName);
        }
        else
            Print("  Risk: {0} (account currency) per normal trade  |  MaxLots: {1}  |  Size rounding: {2}",
                  NormRisk, MaxLots > 0 ? MaxLots.ToString(CultureInfo.InvariantCulture) : "uncapped", SizeRounding);
        if (RiskMode == RiskModeOption.Exponential_Pct_Of_Highest_Balance)
        {
            _peakBalance = Math.Max(PeakStart, Account.Balance);
            Print("{0}", string.Format(CultureInfo.InvariantCulture, "  Risk Mode: Exponential_Pct_Of_Highest_Balance - every normal trade risks {0} % of the highest balance the account has had, in the account's currency, also in a drawdown. Highest balance now {1:F2} (balance {2:F2}, 'Highest Balance To Start From' {3:F2}). The Risk line above (Normal Risk {4}) is not used.",
                  RiskPctOfPeak, _peakBalance, Account.Balance, PeakStart, NormRisk));
        }
        Print("  Symbol {0}: Digits={1} PipSize={2} TickSize={3} TickValue={4} LotSize={5} VolumeMin={6} Step={7} Max={8} (units)",
              SymbolName, Symbol.Digits, Symbol.PipSize, Symbol.TickSize, Symbol.TickValue, Symbol.LotSize,
              Symbol.VolumeInUnitsMin, Symbol.VolumeInUnitsStep, Symbol.VolumeInUnitsMax);
        string d1Text = !D1On ? "D1 is off"
                      : D1Unit == NightRangeUnit.Dollars
                        ? string.Format(CultureInfo.InvariantCulture, "D1 night range on, no orders on a day whose night is above {0:F2} $", D1MaxUsd)
                        : D1Unit == NightRangeUnit.Percent_Of_Price
                          ? string.Format(CultureInfo.InvariantCulture, "D1 night range on, no orders on a day whose night is above {0:F2} % of the price", D1MaxPct)
                          : string.Format(CultureInfo.InvariantCulture, "D1 night range on (Both_Limits), no orders on a day whose night is above {0:F2} $ or above {1:F2} % of the price", D1MaxUsd, D1MaxPct);
        if (DaysSource == TradingDaysSource.Every_Day_No_Rules)
            Print("  Trading Days: Every_Day_No_Rules - no D-rules: every day with a valid zone is traded");
        else
            Print("  Trading Days: {0}", D1On ? "D_Rules - the D-rules decide: " + d1Text
                                              : "D_Rules - D1 is off, so only D2 (if on) can skip a day");
        if (Symbol.TickSize <= 0 || Symbol.TickValue <= 0)
        {
            Print("  STOPPING: the symbol's tick size or tick value is missing, so trade sizes cannot be computed safely.");
            Stop();
            return;
        }

        _zoneBars = MarketData.GetBars(TimeFrame.Minute);
        Print("  Zone bars: M1 series loaded ({0} bars)", _zoneBars.Count);

        if (UseBarCloseConfirm)
        {
            _confirmBars = MarketData.GetBars(ConfirmTimeFrame);
            _prevConfirmBarCount = _confirmBars.Count;
            Print("  Entry: CANDLE CLOSE past entry on {0} (bar-close confirmation)",
                  ConfirmTimeFrame);
        }
        else if (PriceCheckEntry)
        {
            Print("  Entry: PRICE CHECK - no stop orders; a market order at the first price the bot sees at or past the entry level (not rounded), from the order time until the session close");
            if (EntryCheckTiming == EntryCheckTimingOption.First_Price_Of_Each_Minute)
                Print("  Entry Check Timing: First_Price_Of_Each_Minute - the entry check looks only at the first price of each minute, as a one-minute backtest does");
        }
        else
            Print("  Entry: STOP ORDER (immediate price touch — no candle-close confirmation)");
        if (MarginWarning)
            Print("  Margin Warning In The Log: on - a MARGIN WARNING line whenever the money will not hold the full recovery being placed (changes no order)");
        if (SpreadAware)
            Print(!PriceCheckEntry
                ? "  Spread-Aware Pricing: NOT used - it works only with 'Entry Mode' = Price_Check"
                : string.Format(CultureInfo.InvariantCulture, "  Spread-Aware Pricing: on - the bot judges every ask-decided price on the bid + {0} $ (the one-minute backtest's spread) and acts at market; once it sees another spread, the broker's safety orders sit {1} $ further away{2}",
                                OneMinuteSpread, SapSafety, TakeProfitMode == TakeProfitModeOption.Hold_Past_Target ? "; Take-Profit Mode = Hold_Past_Target is NOT used with it" : ""));
        if (D2On)
            Print("  D2: Skip Listed Dates: on - {0}", DaysSource == TradingDaysSource.D_Rules
                ? string.Format("no orders on the {0} listed dates", _d2Days.Count) : "NOT used - the D-rules do not decide with this 'Trading Days' choice");
        if (TakeProfitMode == TakeProfitModeOption.Hold_Past_Target)
            Print(UseBarCloseTakeProfit
                ? "  Take-Profit Mode: Hold_Past_Target is NOT used, because 'Use Bar-Close Take Profit' = true"
                : "  Take-Profit Mode: Hold_Past_Target - the bot keeps the targets; a reached target moves the stop-loss to it, cancels the waiting recovery, and the trade closes at the next minute's first price unless the price comes back first");

        string modeDesc = RecoveryMode == 1 ? "1 = PRE-PLACED at the order time (anti-same-dir guard active)"
                        : RecoveryMode == 2 ? "2 = PRICE COMPARISON (deferred + closing price vs SL)"
                                            : "0 = DEFERRED (default, placed in fill tracker)";
        Print("  RecoveryMode: {0}", modeDesc);
        Print("  ForceRecoveryOnSL: {0}", ForceRecoveryOnSL);
        Print("  Recovery Entry Price: {0}", RecovEntryMode == RecoveryEntryOption.Actual_Stop_Of_The_Normal_Trade
              ? "Actual_Stop_Of_The_Normal_Trade - the recovery stop is placed at the normal trade's own stop-loss price"
              : "Zone_Price - the recovery stop waits at the zone price");
        if (RecovEntryMode == RecoveryEntryOption.Actual_Stop_Of_The_Normal_Trade && RecoveryMode == 1 && !PriceCheckEntry)
            Print("  NOTE: Recovery Placement Mode 1 places the recovery before the normal trade fills, so its real stop-loss is not known yet - the recovery keeps the zone price. Use mode 0 or 2 with Actual_Stop_Of_The_Normal_Trade.");
        Print("  Stop-Loss and Take-Profit Measured From: {0}", FillStops
              ? "The_Fill - the normal trade's stop-loss and take-profit are measured from its real fill, each distance in whole pips"
              : "Zone_Prices - from the zone prices worked out at the order time");
        Print("  Second Recovery Leg Take-Profit: {0}", SecondLegWaits
              ? "After_First_Leg_Closes - a split recovery's second leg gets its take-profit only after the first leg has closed"
              : "Same_As_First_Leg - both legs get the same take-profit at once");
        if (SecondLegWaits && UseBarCloseTakeProfit)
            Print("  NOTE: Second Recovery Leg Take-Profit = After_First_Leg_Closes has no effect with 'Use Bar-Close Take Profit' = true - the bar-close check closes both legs.");
        Print("  Split Recovery: Order Placed First: {0}", SplitOrder == SplitOrderOption.Rest_First_So_Largest_Fills_First
              ? "Rest_First_So_Largest_Fills_First - a split recovery's rest is placed first, so cTrader fills the largest order first"
              : "Largest_First - a split recovery's largest order is placed first (cTrader then fills the rest first)");
        Print("  Sell Take-Profit Counts An Exact Touch: {0}", SellTPExactTouch
              ? "true - every sell's take-profit is moved up a tenth of a tick, so a touch exactly at it would count"
              : "false - the take-profit stays exactly at its level");
        if (SellTPExactTouch && UseBarCloseTakeProfit)
            Print("  NOTE: Sell Take-Profit Counts An Exact Touch has no effect with 'Use Bar-Close Take Profit' = true - the trades have no take-profit to move.");
        if (SecondLegWaits && MaxRecovLots <= 0)
            Print("  NOTE: Second Recovery Leg Take-Profit = After_First_Leg_Closes needs 'Max Recovery Lots Per Order' above 0 - without it the recovery is never split.");
        Print("  Recovery Size Above The Broker's Largest Order: {0}", RecovSize == RecoverySizeOption.Capped_At_The_Largest_Order
              ? string.Format(CultureInfo.InvariantCulture, "Capped_At_The_Largest_Order - the recovery is capped at the broker's largest order ({0} units) and never split", Symbol.VolumeInUnitsMax)
              : string.Format(CultureInfo.InvariantCulture, "Full_Size_Split_Into_Orders - the full recovery, split into orders of at most 'Max Recovery Lots Per Order' (the broker's largest order: {0} units)", Symbol.VolumeInUnitsMax));
        if (RecovSize == RecoverySizeOption.Full_Size_Split_Into_Orders && MaxRecovLots <= 0)
            Print("  NOTE: Recovery Size Above The Broker's Largest Order = Full_Size_Split_Into_Orders needs 'Max Recovery Lots Per Order' above 0 - with 0 a recovery above the broker's largest order goes in as one order, which the broker refuses.");
        if (FillStops && RecovEntryMode != RecoveryEntryOption.Actual_Stop_Of_The_Normal_Trade)
            Print("  NOTE: with The_Fill the normal stop-loss follows the fill, but Recovery Entry Price = Zone_Price keeps the recovery at the zone price - use Actual_Stop_Of_The_Normal_Trade so the recovery waits at the normal trade's stop.");
        PrintAllSettings();
    }

    private bool AnyPctOffset => NormEntryType == OffsetMode.Percent_Of_Zone_Range || NormSLType == OffsetMode.Percent_Of_Zone_Range
                              || RecovEntryType == OffsetMode.Percent_Of_Zone_Range || RecovSLType == OffsetMode.Percent_Of_Zone_Range;

    private static string OffsetText(OffsetMode mode, double fixedOffset, double pct)
    {
        return mode == OffsetMode.Percent_Of_Zone_Range
            ? string.Format(CultureInfo.InvariantCulture, "{0}% of the zone range", pct)
            : string.Format(CultureInfo.InvariantCulture, "{0} fixed", fixedOffset);
    }

    private static string SettingText(object v)
    {
        if (v == null) return "";
        if (v is double) return ((double)v).ToString("0.##########", CultureInfo.InvariantCulture);
        if (v is float)  return ((float)v).ToString("0.##########", CultureInfo.InvariantCulture);
        if (v is int)    return ((int)v).ToString(CultureInfo.InvariantCulture);
        return Convert.ToString(v, CultureInfo.InvariantCulture);
    }

    private void PrintAllSettings()
    {
        try
        {
            Print("  ALL SETTINGS of {0} (compare these lines between two runs):", BotVersion);
            foreach (var p in GetType().GetProperties())
            {
                var a = Attribute.GetCustomAttribute(p, typeof(ParameterAttribute)) as ParameterAttribute;
                if (a == null) continue;
                object v = p.GetValue(this, null);
                string text = v is double ? ((double)v).ToString("0.##########", CultureInfo.InvariantCulture)
                                          : Convert.ToString(v, CultureInfo.InvariantCulture);
                Print("    {0} = {1}", a.Name, text);
            }
        }
        catch (Exception e)
        {
            Print("  (the list of all settings could not be printed: {0})", e.Message);
        }
    }

    // OnTick - runs on every price the bot receives: the steps below, in order.
    protected override void OnTick()
    {
        var eet      = Server.Time;
        var todayStr = eet.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        int eetMin   = eet.Hour * 60 + eet.Minute;
        if (RiskMode == RiskModeOption.Exponential_Pct_Of_Highest_Balance && Account.Balance > _peakBalance) _peakBalance = Account.Balance;

        NudgeSellTakeProfits();

        if (SAP && !_sapRealSpreadSeen && Math.Abs(Symbol.Ask - Symbol.Bid - OneMinuteSpread) > Symbol.TickSize * 0.5)
        {
            _sapRealSpreadSeen = true;
            Print("SAP | {0} | the spread is {1} $, not the one-minute {2} $ - from now on the broker's safety orders sit {3} $ further away",
                  Server.Time.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture), Math.Round(Symbol.Ask - Symbol.Bid, Symbol.Digits), OneMinuteSpread, SapSafety);
        }

        // STEP 1 - a new day: if the day before reached its session close (or carry-over is off), anything left is
        // closed and cancelled (on this symbol, or only this bot's own with 'Close Only This Bot's Own Trades'
        // = Yes); otherwise unfinished trades are carried over. Then today's state is reset.
        if (todayStr != _todayKey)
        {
            if (_todayKey != "")
            {
                bool wasFullClose = _had22 || _exceptionDates.Contains(todayStr);

                if (wasFullClose || !AllowCarryOver)
                {
                    CloseAll();
                    CancelAllPending();
                    _carryOver = false;
                    _carryOverStopIds.Clear();
                    _carryOverPositionIds.Clear();
                }
                else
                {
                    CancelLabel(LBL_BUY);
                    CancelLabel(LBL_SELL);
                    if (_normDir == "")
                    {
                        CancelLabel(LBL_RBUY);
                        CancelLabel(LBL_RBUY2);
                        CancelLabel(LBL_RSELL);
                        CancelLabel(LBL_RSELL2);
                    }
                    else if (_normDir == "BUY")
                    {
                        CancelLabel(LBL_RBUY);
                        CancelLabel(LBL_RBUY2);
                    }
                    else
                    {
                        CancelLabel(LBL_RSELL);
                        CancelLabel(LBL_RSELL2);
                    }

                    _carryOver = HasOpen() || HasPending(LBL_RBUY) || HasPending(LBL_RSELL) ||
                                              HasPending(LBL_RBUY2) || HasPending(LBL_RSELL2);

                    _carryOverStopIds.Clear();
                    foreach (var o in PendingOrders)
                        if (o.SymbolName == SymbolName &&
                            (o.Label == LBL_RBUY  || o.Label == LBL_RSELL ||
                             o.Label == LBL_RBUY2 || o.Label == LBL_RSELL2))
                            _carryOverStopIds.Add(o.Id);

                    _carryOverPositionIds.Clear();
                    foreach (var p in Positions)
                        if (p.SymbolName == SymbolName && (!OwnOnly || IsOwn(p.Label)))
                            _carryOverPositionIds.Add(p.Id);
                }
            }

            _todayKey       = todayStr;
            _placed         = false;
            _had22          = false;
            _normDir        = "";
            _state          = State.Idle;
            _normPositionId = 0L;
            _skipLoggedToday = false;
            _dRulesCheckedToday = false;
            _dRulesSkipToday    = false;
            _secondLegTP    = 0;
        }

        // STEP 2 - trades carried over from an earlier day are watched until they close.
        if (_carryOver)
        {
            bool coNormOpen  = false;
            bool coRecovOpen = false;
            foreach (var p in Positions)
            {
                if (!_carryOverPositionIds.Contains(p.Id)) continue;
                if (p.Label == LBL_BUY  || p.Label == LBL_SELL)  coNormOpen  = true;
                if (p.Label == LBL_RBUY  || p.Label == LBL_RSELL ||
                    p.Label == LBL_RBUY2 || p.Label == LBL_RSELL2) coRecovOpen = true;
            }

            bool coRecovPend = false;
            foreach (var o in PendingOrders)
                if (_carryOverStopIds.Contains(o.Id)) { coRecovPend = true; break; }

            if (!coNormOpen && coRecovPend && !coRecovOpen
                && _carryOverStopIds.Count > 0)
            {
                var toCancel = new List<PendingOrder>();
                foreach (var o in PendingOrders)
                    if (_carryOverStopIds.Contains(o.Id)) toCancel.Add(o);
                foreach (var o in toCancel) CancelPendingOrder(o);
                _carryOverStopIds.Clear();
                Print("Carry-over recovery stop cancelled (normal closed at TP)");
            }

            if (!coNormOpen && !coRecovPend && !coRecovOpen)
            {
                _carryOver = false;
                _carryOverStopIds.Clear();
                _carryOverPositionIds.Clear();
            }
        }

        // STEP 3 - the order time: the D-rules are checked once (when they decide); on a day they do not skip,
        // PlaceAllOrders works out the zone, the levels, the sizes and the orders.
        if (!_placed && !_dRulesCheckedToday && eetMin >= _placeTotalMin && eetMin <= _placeTotalMin + 4
            && _state == State.Idle && DRulesDecide(todayStr))
            CheckDRules(todayStr);
        if (!_placed && eetMin >= _placeTotalMin && eetMin <= _placeTotalMin + 4
            && _state == State.Idle && !_dRulesSkipToday)
            PlaceAllOrders();

        // STEP 4 - Stop_Order mode: once a normal order has filled, the other one is cancelled and the recovery
        // order is placed.
        if (_state == State.WaitingFill)
        {
            bool buyFilled  = RecoveryIdTracking ? TodayHasOpen(LBL_BUY)  : HasOpen(LBL_BUY);
            bool sellFilled = RecoveryIdTracking ? TodayHasOpen(LBL_SELL) : HasOpen(LBL_SELL);

            if (buyFilled)
            {
                CancelLabel(LBL_SELL);
                CloseLabel(LBL_SELL);
                if (FillStops) SetStopsFromFill(LBL_BUY, true);

                if (RecoveryIdTracking)
                {
                    foreach (var p in Positions)
                    {
                        if (p.SymbolName != SymbolName || p.Label != LBL_BUY) continue;
                        if (_carryOverPositionIds.Contains(p.Id)) continue;
                        _normPositionId = p.Id;
                        break;
                    }
                }

                if (RecoveryMode == 1)
                {
                    CancelLabel(LBL_RBUY);
                    CloseLabel(LBL_RBUY);
                    CancelLabel(LBL_RBUY2);
                    CloseLabel(LBL_RBUY2);
                }
                else
                {
                    UseActualStopForRecovery(TradeType.Sell, LBL_BUY);
                    PlaceRecovOrders(TradeType.Sell, _recovUnits, _rSellEntry,
                                    LBL_RSELL, LBL_RSELL2, _rSellSL, _rSellTP);
                }

                _normDir = "BUY";
                _state   = State.NormOpen;
            }
            else if (sellFilled)
            {
                CancelLabel(LBL_BUY);
                CloseLabel(LBL_BUY);
                if (FillStops) SetStopsFromFill(LBL_SELL, false);

                if (RecoveryIdTracking)
                {
                    foreach (var p in Positions)
                    {
                        if (p.SymbolName != SymbolName || p.Label != LBL_SELL) continue;
                        if (_carryOverPositionIds.Contains(p.Id)) continue;
                        _normPositionId = p.Id;
                        break;
                    }
                }

                if (RecoveryMode == 1)
                {
                    CancelLabel(LBL_RSELL);
                    CloseLabel(LBL_RSELL);
                    CancelLabel(LBL_RSELL2);
                    CloseLabel(LBL_RSELL2);
                }
                else
                {
                    UseActualStopForRecovery(TradeType.Buy, LBL_SELL);
                    PlaceRecovOrders(TradeType.Buy, _recovUnits, _rBuyEntry,
                                    LBL_RBUY, LBL_RBUY2, _rBuySL, _rBuyTP);
                }

                _normDir = "SELL";
                _state   = State.NormOpen;
            }
        }

        // STEP 5 - Candle_Close mode: a candle closing at or past an entry level opens the normal trade at market.
        if (UseBarCloseConfirm && _placed && _state == State.WaitingFill
            && _confirmBars != null)
        {
            int count = _confirmBars.Count;
            if (count > _prevConfirmBarCount)
            {
                _prevConfirmBarCount = count;
                CheckBarCloseEntry();
            }
        }

        // STEP 6 - Price_Check mode: a price at or past an entry level opens the normal trade at market.
        if (PriceCheckEntry && _placed && _state == State.WaitingFill && EntryCheckDue())
            CheckPriceEntry();

        // STEP 6b - Take-Profit Mode = Hold_Past_Target: a reached target is protected, and the trade is closed at the
        // next minute's first price.
        ManageHoldTargets();

        // STEP 6c - Spread-Aware Pricing: the sells' exits and the recovery's buy entry are judged on the one-minute
        // ask and done at market.
        ManageSpreadAware();

        // STEP 7 - the normal trade has closed: after a stop-out the recovery stays; after a take-profit it is cancelled.
        if (_state == State.NormOpen)
        {
            bool normStillOpen;
            if (RecoveryIdTracking && _normPositionId != 0L)
            {
                normStillOpen = false;
                foreach (var p in Positions)
                    if (p.Id == _normPositionId) { normStillOpen = true; break; }
            }
            else
            {
                normStillOpen = HasOpen(LBL_BUY) || HasOpen(LBL_SELL);
            }

            if (!normStillOpen)
            {

                if (HasOpen(LBL_RBUY) || HasOpen(LBL_RSELL) ||
                    HasOpen(LBL_RBUY2) || HasOpen(LBL_RSELL2))
                {
                    AdjustRecovTPForSlippage();
                    _state = State.RecovOpen;
                }
                else if (HasPending(LBL_RBUY) || HasPending(LBL_RSELL) ||
                         HasPending(LBL_RBUY2) || HasPending(LBL_RSELL2))
                {

                    bool keepRecovery;

                    if (ForceRecoveryOnSL)
                    {
                        keepRecovery = true;
                    }
                    else if (RecoveryIdTracking)
                    {
                        int idResult = NormClosedAtSLById();
                        if (idResult == 1)
                            keepRecovery = true;
                        else if (idResult == -1)
                            keepRecovery = false;
                        else
                            keepRecovery = true;
                    }
                    else if (RecoveryOnNetLoss && StoppedOutByLivePrice())
                    {
                        keepRecovery = true;
                    }
                    else
                    {
                        keepRecovery = NormalWasStoppedOut();
                    }

                    if (keepRecovery)
                    {
                        _state = State.RecovOpen;
                    }
                    else
                    {
                        CancelLabel(LBL_RBUY);
                        CancelLabel(LBL_RBUY2);
                        CancelLabel(LBL_RSELL);
                        CancelLabel(LBL_RSELL2);
                        _state = State.Done;
                    }
                }
                else
                {

                    bool shouldReplace = false;

                    if (ForceRecoveryOnSL && StoppedOutByPrice() && _normDir != "")
                    {
                        shouldReplace = true;
                        Print("{0} | FORCE RECOVERY — SL confirmed by price, re-placing", dk());
                    }
                    else if (RecoveryIdTracking && _normDir != "")
                    {
                        int idResult = NormClosedAtSLById();
                        if (idResult == 1)
                        {
                            shouldReplace = true;
                            Print("{0} | ID RECOVERY — SL confirmed by History ID, re-placing", dk());
                        }
                    }

                    if (shouldReplace)
                    {
                        if (_normDir == "BUY")
                            PlaceRecovOrders(TradeType.Sell, _recovUnits, _rSellEntry,
                                             LBL_RSELL, LBL_RSELL2, _rSellSL, _rSellTP);
                        else
                            PlaceRecovOrders(TradeType.Buy, _recovUnits, _rBuyEntry,
                                             LBL_RBUY, LBL_RBUY2, _rBuySL, _rBuyTP);
                        _state = State.RecovOpen;
                    }
                    else
                    {
                        _state = State.Done;
                    }
                }
            }
        }

        // STEP 8 - every recovery trade has closed: nothing more happens today.
        if (_state == State.RecovOpen)
            if (!HasOpen(LBL_RBUY)  && !HasOpen(LBL_RSELL) &&
                !HasOpen(LBL_RBUY2) && !HasOpen(LBL_RSELL2))
                _state = State.Done;

        // STEP 9 - a split recovery's second order gets its take-profit once the first one has closed.
        if (SecondLegWaits && !UseBarCloseTakeProfit)
            ManageSecondLeg();

        // STEP 10 - Bar-Close Take-Profit: trades close at candle closes at or past their targets.
        if (UseBarCloseTakeProfit && (_state == State.NormOpen || _state == State.RecovOpen))
        {
            int m1Count = _zoneBars.Count;
            if (m1Count != _lastM1Count)
            {
                _lastM1Count = m1Count;
                CheckBarCloseTP();
            }
        }

        // STEP 11 - the session close: every open trade is closed and every waiting order is cancelled (on this symbol,
        // or only this bot's own with 'Close Only This Bot's Own Trades' = Yes).
        if (eetMin >= _closeTotalMin && !_had22)
        {
            _had22 = true;
            CloseAll();
            CancelAllPending();
            _state = State.Done;
        }

        // STEP 12 - a safety net a while after the session close: anything still open is closed (the same choice).
        if (eetMin >= _backstopTotalMin && HasOpen())
        { CloseAll(); CancelAllPending(); }
    }

    // PlaceAllOrders - at the order time: today's zone, the entry and stop-loss levels, the take-profits, the trade
    // sizes, and the orders (stop orders, or the levels the price checks watch).
    private void PlaceAllOrders()
    {
        double zh = GetZoneHigh();
        double zl = GetZoneLow();

        if (zh <= 0 || zl <= 0 || zh <= zl)
        {
            Print("zone invalid (ZH={0} ZL={1}), skipping day", zh, zl);
            _placed = true;
            _state  = State.Done;
            return;
        }

        double range         = zh - zl;
        int    dps           = PriceDPs;
        bool   pctOffsets    = AnyPctOffset;
        double nEO           = NormEntryType  == OffsetMode.Percent_Of_Zone_Range ? range * NormEntryPct  / 100.0 : NormEntryOffset;
        double nSO           = NormSLType     == OffsetMode.Percent_Of_Zone_Range ? range * NormSLPct     / 100.0 : NormSLOffset;
        double rEO           = RecovEntryType == OffsetMode.Percent_Of_Zone_Range ? range * RecovEntryPct / 100.0 : RecovEntryOffset;
        double rSO           = RecovSLType    == OffsetMode.Percent_Of_Zone_Range ? range * RecovSLPct    / 100.0 : RecovSLOffset;
        double normSLDist    = range + nEO + nSO;
        double recovSLDist   = range + rEO + rSO;
        _recovSLDist         = recovSLDist;
        double valuePerMove  = RiskCurrency == RiskCurrencyOption.US_Dollars ? 1.0 : Symbol.TickValue / Symbol.TickSize;
        double riskMoney     = NormRisk;
        bool   expRisk       = RiskMode == RiskModeOption.Exponential_Pct_Of_Highest_Balance;
        if (expRisk)
        {
            if (Account.Balance > _peakBalance) _peakBalance = Account.Balance;
            riskMoney    = _peakBalance * RiskPctOfPeak / 100.0;
            valuePerMove = Symbol.TickValue / Symbol.TickSize;
        }
        double rawUnits      = riskMoney / (normSLDist * valuePerMove);
               _normUnits    = Symbol.NormalizeVolumeInUnits(rawUnits,
                                    SizeRounding == SizeRoundingOption.Nearest ? RoundingMode.ToNearest : RoundingMode.Down);
        if (_normUnits < Symbol.VolumeInUnitsMin) _normUnits = Symbol.VolumeInUnitsMin;
        if (rawUnits > Symbol.VolumeInUnitsMax)
            Print("{0}", string.Format(CultureInfo.InvariantCulture, "{0} | NOTE: the normal size {1:F0} units is above the broker's largest order {2} units - the normal trade is {3} units, so it risks less than planned",
                  dk(), rawUnits, Symbol.VolumeInUnitsMax, _normUnits));
        if (expRisk)
            Print("{0}", string.Format(CultureInfo.InvariantCulture, "{0} | RISK (Exponential): highest balance {1:F2}, balance {2:F2} ({3:F2} % below the highest) - {4} % of the highest = {5:F2} in the account's currency; stop distance {6}; normal size {7} units",
                  dk(), _peakBalance, Account.Balance, _peakBalance > 0 ? 100.0 * (_peakBalance - Account.Balance) / _peakBalance : 0, RiskPctOfPeak, riskMoney,
                  normSLDist.ToString("0.#####", CultureInfo.InvariantCulture), _normUnits));
        if (MaxLots > 0)
            _normUnits = Math.Max(Symbol.VolumeInUnitsMin, Math.Min(_normUnits,
                         Symbol.NormalizeVolumeInUnits(Symbol.QuantityToVolumeInUnits(MaxLots), RoundingMode.Down)));
        double recovUnits    = RecovSize == RecoverySizeOption.Capped_At_The_Largest_Order
                             ? Symbol.NormalizeVolumeInUnits(_normUnits * RecovMultiplier, RoundingMode.Down)
                             : FullRecoveryUnits(_normUnits * RecovMultiplier);

        double buyEntry   = Math.Round(zh + nEO,  dps);
        double sellEntry  = Math.Round(zl - nEO,  dps);
        double buySL      = Math.Round(zl - nSO,  dps);
        double sellSL     = Math.Round(zh + nSO,  dps);
        double buyTP      = Math.Round(buyEntry  + Math.Round(NormTPK  * normSLDist,  dps), dps);
        double sellTP     = Math.Round(sellEntry - Math.Round(NormTPK  * normSLDist,  dps), dps);

        double rSellEntry = Math.Round(zl - rEO, dps);
        double rBuyEntry  = Math.Round(zh + rEO, dps);
        double rSellSL    = Math.Round(zh + rSO, dps);
        double rBuySL     = Math.Round(zl - rSO, dps);
        double rSellTP    = Math.Round(rSellEntry - Math.Round(RecovTPK * recovSLDist, dps), dps);
        double rBuyTP     = Math.Round(rBuyEntry  + Math.Round(RecovTPK * recovSLDist, dps), dps);

        _pcBuyLevel  = zh + nEO;
        _pcSellLevel = zl - nEO;
        _fillStopDist  = (NormEntryType  == OffsetMode.Percent_Of_Zone_Range && NormSLType  == OffsetMode.Percent_Of_Zone_Range)
                         ? range * (1.0 + NormEntryPct  / 100.0 + NormSLPct  / 100.0) : normSLDist;
        _fillRecovDist = (RecovEntryType == OffsetMode.Percent_Of_Zone_Range && RecovSLType == OffsetMode.Percent_Of_Zone_Range)
                         ? range * (1.0 + RecovEntryPct / 100.0 + RecovSLPct / 100.0) : recovSLDist;
        _fillStopPips      = Math.Round(_fillStopDist / Symbol.PipSize);
        _fillTPPips        = Math.Round(NormTPK * _fillStopDist / Symbol.PipSize);
        _fillRecovStopPips = Math.Round(_fillRecovDist / Symbol.PipSize);
        _fillRecovTPPips   = Math.Round(RecovTPK * _fillRecovDist / Symbol.PipSize);
        double oBuySL = buySL, oBuyTP = buyTP, oSellSL = sellSL, oSellTP = sellTP;
        if (FillStops)
        {
            double sd = _fillStopPips * Symbol.PipSize, td = _fillTPPips * Symbol.PipSize;
            oBuySL  = Math.Round(buyEntry  - sd, dps); oBuyTP  = Math.Round(buyEntry  + td, dps);
            oSellSL = Math.Round(sellEntry + sd, dps); oSellTP = Math.Round(sellEntry - td, dps);
        }

        bool placeBuy  = true;
        bool placeSell = true;

        _recovUnits  = recovUnits;
        _rSellEntry = rSellEntry; _rSellSL = rSellSL; _rSellTP = rSellTP;
        _rBuyEntry  = rBuyEntry;  _rBuySL  = rBuySL;  _rBuyTP  = rBuyTP;

        _normBuyEntry  = buyEntry;   _normSellEntry = sellEntry;
        _normBuySL     = buySL;      _normSellSL    = sellSL;
        _normBuyTP     = buyTP;      _normSellTP    = sellTP;
        _dayPlaceBuy   = placeBuy;   _dayPlaceSell  = placeSell;

        bool buyBreached  = Symbol.Ask >= buyEntry;
        bool sellBreached = Symbol.Bid <= sellEntry;

        if (buyBreached && sellBreached)
        {
            Print("{0} | BOTH normal entries breached (Ask={1:F2} Bid={2:F2}) — skip day",
                  dk(), Symbol.Ask, Symbol.Bid);
            _placed = true;
            _state  = State.Done;
            return;
        }

        if (buyBreached && placeBuy && !UseBarCloseConfirm && !PriceCheckEntry)
        {
            Print("{0} | BUY entry {1:F2} already breached (Ask={2:F2}) — BUY only, recovery deferred",
                  dk(), buyEntry, Symbol.Ask);
            SafePlaceOrder(TradeType.Buy, _normUnits, buyEntry, LBL_BUY, oBuySL, oBuyTP);
        }
        else if (sellBreached && placeSell && !UseBarCloseConfirm && !PriceCheckEntry)
        {
            Print("{0} | SELL entry {1:F2} already breached (Bid={2:F2}) — SELL only, recovery deferred",
                  dk(), sellEntry, Symbol.Bid);
            SafePlaceOrder(TradeType.Sell, _normUnits, sellEntry, LBL_SELL, oSellSL, oSellTP);
        }
        else if (PriceCheckEntry)
        {
            Print("{0} | PRICE CHECK mode: a market order at the first price at or past the entry level, not rounded (BUY when the ask >= {1}, SELL when the bid <= {2})",
                  dk(), _pcBuyLevel, _pcSellLevel);
        }
        else if (UseBarCloseConfirm)
        {
            _prevConfirmBarCount = _confirmBars.Count;

            if (buyBreached && placeBuy)
                Print("{0} | BUY entry {1:F2} breached at the order time — UseBarCloseConfirm overrides, waiting for candle close",
                      dk(), buyEntry);
            else if (sellBreached && placeSell)
                Print("{0} | SELL entry {1:F2} breached at the order time — UseBarCloseConfirm overrides, waiting for candle close",
                      dk(), sellEntry);
            else
                Print("{0} | BAR-CLOSE mode: waiting for {1} candle close past entry (BUY≥{2:F2}  SELL≤{3:F2})",
                      dk(), ConfirmTimeFrame, buyEntry, sellEntry);
        }
        else
        {
            if (RecoveryMode == 1)
            {
                if (placeBuy)
                {
                    SafePlaceOrder(TradeType.Buy,  _normUnits, buyEntry,   LBL_BUY,   oBuySL,   oBuyTP);
                    PlaceRecovOrders(TradeType.Sell, recovUnits, rSellEntry,
                                    LBL_RSELL, LBL_RSELL2, rSellSL, rSellTP);
                }
                if (placeSell)
                {
                    SafePlaceOrder(TradeType.Sell, _normUnits, sellEntry,  LBL_SELL,  oSellSL,  oSellTP);
                    PlaceRecovOrders(TradeType.Buy, recovUnits, rBuyEntry,
                                    LBL_RBUY, LBL_RBUY2, rBuySL, rBuyTP);
                }
            }
            else
            {
                if (placeBuy)
                    SafePlaceOrder(TradeType.Buy,  _normUnits, buyEntry,  LBL_BUY,  oBuySL,  oBuyTP);
                if (placeSell)
                    SafePlaceOrder(TradeType.Sell, _normUnits, sellEntry, LBL_SELL, oSellSL, oSellTP);
            }
        }

        _placed = true;
        _state  = State.WaitingFill;

        Print("{0} | ZH={1} ZL={2} Range={3:F2} | dps={4}",
              dk(), zh, zl, range, dps);
        Print("  Normal   | buy entry={0} sell entry={1} | buy SL={2} sell SL={3} | buy TP={4} sell TP={5} | lots={6} SLdist={7:F2}",
              buyEntry, sellEntry, buySL, sellSL, buyTP, sellTP, _normUnits, normSLDist);
        Print("  Recovery | buy entry={0} sell entry={1} | buy SL={2} sell SL={3} | buy TP={4} sell TP={5} | lots={6} SLdist={7:F2}",
              rBuyEntry, rSellEntry, rBuySL, rSellSL, rBuyTP, rSellTP, recovUnits, recovSLDist);
        if (FillStops)
            Print("  The_Fill | stop distance {0:0.#####} -> stop-loss {1} pips, take-profit {2} pips from the fill | recovery {3:0.#####} -> {4} / {5} pips",
                  _fillStopDist, _fillStopPips, _fillTPPips, _fillRecovDist, _fillRecovStopPips, _fillRecovTPPips);
        if (pctOffsets)
            Print("  Offsets  | range {0:F2} | normal entry {1:F3} ({2}) SL {3:F3} ({4}) | recovery entry {5:F3} ({6}) SL {7:F3} ({8})",
                  range, nEO, ModeShort(NormEntryType, NormEntryPct), nSO, ModeShort(NormSLType, NormSLPct),
                  rEO, ModeShort(RecovEntryType, RecovEntryPct), rSO, ModeShort(RecovSLType, RecovSLPct));
    }

    private double FullRecoveryUnits(double units)
    {
        double step = Symbol.VolumeInUnitsStep > 0 ? Symbol.VolumeInUnitsStep : 1;
        double v    = Math.Floor(units / step + 1e-9) * step;
        return Math.Max(v, Symbol.VolumeInUnitsMin);
    }

    private static string ModeShort(OffsetMode mode, double pct)
    {
        return mode == OffsetMode.Percent_Of_Zone_Range ? string.Format(CultureInfo.InvariantCulture, "{0}%", pct) : "fixed";
    }

    private void UseActualStopForRecovery(TradeType recovType, string normalLabel)
    {
        if (RecovEntryMode != RecoveryEntryOption.Actual_Stop_Of_The_Normal_Trade) return;
        Position normal = null;
        foreach (var p in Positions)
        {
            if (p.SymbolName != SymbolName || p.Label != normalLabel) continue;
            if (_carryOverPositionIds.Contains(p.Id)) continue;
            normal = p;
            break;
        }
        if (normal == null || !normal.StopLoss.HasValue || _recovSLDist <= 0)
        {
            Print("{0} | Recovery Entry Price = Actual_Stop: the normal trade's stop-loss was not found - this recovery uses the zone price", dk());
            return;
        }
        int    dps    = PriceDPs;
        double entry  = Math.Round(normal.StopLoss.Value, dps);
        if (SAP && recovType == TradeType.Buy && _sapSellSL.ContainsKey(normal.Id)) entry = Math.Round(_sapSellSL[normal.Id], dps);
        double tpDist = Math.Round(RecovTPK * _recovSLDist, dps);
        double slDist = _recovSLDist;
        if (FillStops)
        {
            double nFill = recovType == TradeType.Sell ? normal.EntryPrice - SapDelta : normal.EntryPrice;
            entry  = Math.Round(recovType == TradeType.Sell ? nFill - _fillStopDist : nFill + _fillStopDist, dps);
            slDist = _fillRecovStopPips * Symbol.PipSize;
            tpDist = _fillRecovTPPips   * Symbol.PipSize;
        }
        double zonePrice;
        if (recovType == TradeType.Sell)
        {
            zonePrice   = _rSellEntry;
            _rSellEntry = entry;
            _rSellSL    = Math.Round(entry + slDist, dps);
            _rSellTP    = Math.Round(entry - tpDist, dps);
        }
        else
        {
            zonePrice  = _rBuyEntry;
            _rBuyEntry = entry;
            _rBuySL    = Math.Round(entry - slDist, dps);
            _rBuyTP    = Math.Round(entry + tpDist, dps);
        }
        Print("{0} | Recovery {1} stop at the normal trade's actual stop-loss {2} (the zone price would have been {3}) | SL {4} TP {5}",
              dk(), recovType, entry, zonePrice,
              recovType == TradeType.Sell ? _rSellSL : _rBuySL, recovType == TradeType.Sell ? _rSellTP : _rBuyTP);
    }

    private void WarnIfMarginShort(double totalUnits)
    {
        try
        {
            double openUnits = 0, lossAtStop = 0, valuePerMove = Symbol.TickValue / Symbol.TickSize;
            foreach (var p in Positions)
            {
                if (p.SymbolName != SymbolName) continue;
                openUnits += p.VolumeInUnits;
                if (p.StopLoss.HasValue) lossAtStop += Math.Abs(p.EntryPrice - p.StopLoss.Value) * p.VolumeInUnits * valuePerMove;
            }
            double used = Account.Margin;
            if (openUnits <= 0 || used <= 0) return;
            double perUnit = used / openUnits, need = totalUnits * perUnit, money = Account.Balance - lossAtStop;
            if (need <= money) return;
            _marginWarnDays.Add(dk());
            Print("MARGIN WARNING | {0} | the full recovery, {1} units, needs about {2} of margin ({3} per unit, as cTrader counts the open normal trade); when it triggers the account will have about {4} (the balance minus the normal trade's loss at its stop-loss; cTrader counts two opposite trades' margin on the larger side only) - about {5} short, room for about {6} units. cTrader may refuse part of the recovery (it fills the largest order first). This line changes no order.",
                  dk(), totalUnits, need.ToString("F2", CultureInfo.InvariantCulture), perUnit.ToString("F4", CultureInfo.InvariantCulture),
                  money.ToString("F2", CultureInfo.InvariantCulture), (need - money).ToString("F2", CultureInfo.InvariantCulture),
                  Math.Floor(Math.Max(0, money) / perUnit).ToString("F0", CultureInfo.InvariantCulture));
        }
        catch (Exception e) { Print("MARGIN WARNING | {0} | the margin check could not run: {1}", dk(), e.Message); }
    }

    private void SetTarget(Position p, double tp)
    {
        if (!HoldMode) { p.ModifyTakeProfitPrice(tp); return; }
        _holdTarget[p.Id] = tp;
    }
    private double? TargetOf(Position p)
    {
        if (!HoldMode) return p.TakeProfit;
        double v; return _holdTarget.TryGetValue(p.Id, out v) ? v : (double?)null;
    }

    private void ManageHoldTargets()
    {
        if (!HoldMode) return;
        var now = Server.Time;
        var minute = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute, 0);
        var open = new List<Position>();
        foreach (var p in Positions) if (p.SymbolName == SymbolName) open.Add(p);
        var ids = new HashSet<long>();
        var closed = new HashSet<long>();
        foreach (var p in open)
        {
            ids.Add(p.Id);
            double pips;
            bool laterLeg = p.Label == LBL_RBUY2 || p.Label == LBL_RSELL2;
            if (_holdTarget.ContainsKey(p.Id) || _carryOverPositionIds.Contains(p.Id) || (SecondLegWaits && laterLeg)) continue;
            if (!_holdPendingTPPips.TryGetValue(p.Label, out pips)) continue;
            bool buy = p.TradeType == TradeType.Buy;
            _holdTarget[p.Id] = Math.Round(buy ? p.EntryPrice + pips * Symbol.PipSize : p.EntryPrice - pips * Symbol.PipSize, PriceDPs);
        }
        double tick = Symbol.TickSize > 0 ? Symbol.TickSize : Symbol.PipSize;
        foreach (var p in open)
        {
            double target;
            if (closed.Contains(p.Id) || !_holdTarget.TryGetValue(p.Id, out target)) continue;
            bool buy = p.TradeType == TradeType.Buy;
            double px = buy ? Symbol.Bid : Symbol.Ask;
            DateTime reached;
            if (_holdReached.TryGetValue(p.Id, out reached))
            {
                if (minute > reached)
                {
                    _holdClosedNextMinute++; closed.Add(p.Id);
                    Print("HOLD | {0} | {1} closed at the next minute's first price {2} - {3} $ past its target {4}", dk(), p.Label, px,
                          (buy ? px - target : target - px).ToString("F2", CultureInfo.InvariantCulture), target);
                    ClosePosition(p);
                }
                continue;
            }
            if (!(buy ? px >= target : px <= (SellTPExactTouch ? target + tick * 0.1 : target))) continue;
            HoldTargetReached(p, target, minute, closed);
            if (SecondLegWaits && (p.Label == LBL_RBUY || p.Label == LBL_RSELL))
            {
                string l2 = p.Label == LBL_RBUY ? LBL_RBUY2 : LBL_RSELL2;
                foreach (var s in open)
                    if (s.Label == l2 && !closed.Contains(s.Id) && !_carryOverPositionIds.Contains(s.Id) && !_holdReached.ContainsKey(s.Id))
                    {
                        _holdTarget[s.Id] = target;
                        HoldTargetReached(s, target, minute, closed);
                    }
            }
        }
        foreach (var k in new List<long>(_holdTarget.Keys)) if (!ids.Contains(k)) { _holdTarget.Remove(k); _holdReached.Remove(k); }
    }
    private void HoldTargetReached(Position p, double target, DateTime minute, HashSet<long> closed)
    {
        bool buy = p.TradeType == TradeType.Buy, normal = p.Label == LBL_BUY || p.Label == LBL_SELL;
        double px = buy ? Symbol.Bid : Symbol.Ask;
        _holdReached[p.Id] = minute; _holdReachedCount++;
        if (normal && !ForceRecoveryOnSL)
        {
            CancelLabel(LBL_RBUY); CancelLabel(LBL_RBUY2); CancelLabel(LBL_RSELL); CancelLabel(LBL_RSELL2);
        }
        bool stopSet = false;
        if (buy ? target < Symbol.Bid : target > Symbol.Ask)
        {
            p.ModifyStopLossPrice(target);
            stopSet = p.StopLoss.HasValue && Math.Abs(p.StopLoss.Value - target) <= Symbol.PipSize * 1.5;
        }
        string rec = normal && !ForceRecoveryOnSL ? ", the waiting recovery cancelled" : "";
        if (!stopSet)
        {
            _holdClosedAtOnce++; closed.Add(p.Id);
            Print("HOLD | {0} | {1} reached its target {2} (price {3}){4}; the stop-loss cannot sit at the target - closed at market now", dk(), p.Label, target, px, rec);
            ClosePosition(p);
            return;
        }
        Print("HOLD | {0} | {1} reached its target {2} (price {3}){4} - stop-loss moved to {5}; it closes at the next minute's first price unless the price comes back",
              dk(), p.Label, target, px, rec, p.StopLoss.Value);
    }

    private void SapArmSell(Position p)
    {
        if (!SAP || p == null || p.TradeType != TradeType.Sell || !p.StopLoss.HasValue) return;
        bool open = false;
        foreach (var q in Positions) if (q.Id == p.Id) { open = true; break; }
        if (!open) return;
        double sl1 = p.StopLoss.Value, safety = SapSafetyNow;
        _sapSellSL[p.Id] = sl1;
        if (safety > 0) p.ModifyStopLossPrice(Math.Round(sl1 + safety, PriceDPs));
        Print("SAP | {0} | {1} SELL at {2}: the bot closes it when the one-minute ask reaches the take-profit {3} or the stop-loss {4}; the broker's stop-loss {5}",
              dk(), p.Label, p.EntryPrice, p.TakeProfit.HasValue ? p.TakeProfit.Value.ToString("0.#####", CultureInfo.InvariantCulture) : "(none yet)",
              sl1.ToString("0.#####", CultureInfo.InvariantCulture), p.StopLoss.HasValue ? p.StopLoss.Value.ToString("0.#####", CultureInfo.InvariantCulture) : "(none)");
    }

    private void SapRecordPaid(Position p, double delta)
    {
        if (!SAP || p == null || delta == 0) return;
        double tick = Symbol.TickSize > 0 ? Symbol.TickSize : Symbol.PipSize, old;
        double v = delta / tick * Symbol.TickValue * p.VolumeInUnits;
        _sapPaid[p.Id] = (_sapPaid.TryGetValue(p.Id, out old) ? old : 0) + v;
    }
    private double OneMinNet(HistoricalTrade h)
    {
        double v;
        return SAP && _sapPaid.TryGetValue(h.PositionId, out v) ? h.NetProfit + v : h.NetProfit;
    }

    private void ManageSpreadAware()
    {
        if (!SAP) return;
        double ask1 = OneMinAsk;
        var sells = new List<Position>();
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && p.TradeType == TradeType.Sell) sells.Add(p);
        foreach (var p in sells)
        {
            if (!_sapSellSL.ContainsKey(p.Id))
            {
                if (p.Label != LBL_RSELL && p.Label != LBL_RSELL2) continue;
                SapArmSell(p);
                if (!_sapSellSL.ContainsKey(p.Id)) continue;
            }
            double sl1 = _sapSellSL[p.Id];
            if (p.TakeProfit.HasValue && ask1 <= p.TakeProfit.Value)
            {
                _sapTPCloses++;
                Print("SAP | {0} | {1}: the one-minute ask {2} is at or below the take-profit {3} - closed at market (ask {4})", dk(), p.Label,
                      ask1.ToString("0.#####", CultureInfo.InvariantCulture), p.TakeProfit.Value.ToString("0.#####", CultureInfo.InvariantCulture), Symbol.Ask);
                SapRecordPaid(p, SapDelta);
                ClosePosition(p);
                continue;
            }
            if (ask1 >= sl1)
            {
                _sapSLCloses++;
                Print("SAP | {0} | {1}: the one-minute ask {2} is at or above the one-minute stop-loss {3} - closed at market (ask {4})", dk(), p.Label,
                      ask1.ToString("0.#####", CultureInfo.InvariantCulture), sl1.ToString("0.#####", CultureInfo.InvariantCulture), Symbol.Ask);
                if (p.Label == LBL_SELL && !_carryOverPositionIds.Contains(p.Id)) SapBuyRecoveryStops(ask1);
                SapRecordPaid(p, SapDelta);
                ClosePosition(p);
            }
        }
        SapBuyRecoveryStops(ask1);
        var buys = new List<Position>();
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && p.TradeType == TradeType.Buy && (p.Label == LBL_RBUY || p.Label == LBL_RBUY2)) buys.Add(p);
        foreach (var p in buys)
        {
            if (_sapBuySeen.Contains(p.Id)) continue;
            _sapBuySeen.Add(p.Id);
            double d = SapDelta;
            if (d <= 0) continue;
            SapRecordPaid(p, d);
            if (p.StopLoss.HasValue) p.ModifyStopLossPrice(Math.Round(p.StopLoss.Value - d, PriceDPs));
            if (p.TakeProfit.HasValue)
            {
                double tp = Math.Round(p.TakeProfit.Value - d, PriceDPs);
                if (Symbol.Bid >= tp) { Print("SAP | {0} | {1}: filled by the broker's safety stop at {2}; its take-profit measured from the one-minute fill, {3}, is reached - closed at market", dk(), p.Label, p.EntryPrice, tp); ClosePosition(p); continue; }
                p.ModifyTakeProfitPrice(tp);
            }
            Print("SAP | {0} | {1}: filled by the broker's safety stop at {2} - stop-loss and take-profit moved down by the extra spread {3} (now {4} / {5})", dk(), p.Label, p.EntryPrice, d,
                  p.StopLoss.HasValue ? p.StopLoss.Value.ToString("0.#####", CultureInfo.InvariantCulture) : "(none)", p.TakeProfit.HasValue ? p.TakeProfit.Value.ToString("0.#####", CultureInfo.InvariantCulture) : "(none yet)");
        }
        var now = new HashSet<long>();
        foreach (var p in Positions) now.Add(p.Id);
        foreach (var k in new List<long>(_sapSellSL.Keys)) if (!now.Contains(k)) _sapSellSL.Remove(k);
        _sapBuySeen.IntersectWith(now);
    }

    private void SapBuyRecoveryStops(double ask1)
    {
        if (_sapBuyEntry.Count == 0) return;
        var reached = new List<PendingOrder>();
        var live = new HashSet<long>();
        foreach (var o in PendingOrders)
        {
            if (o.SymbolName != SymbolName || o.TradeType != TradeType.Buy) continue;
            double e1;
            if (!_sapBuyEntry.TryGetValue(o.Id, out e1)) continue;
            live.Add(o.Id);
            if (ask1 >= e1) reached.Add(o);
        }
        foreach (var k in new List<long>(_sapBuyEntry.Keys)) if (!live.Contains(k)) _sapBuyEntry.Remove(k);
        if (reached.Count == 0) return;
        reached.Sort((a, b) => b.Id.CompareTo(a.Id));
        int dps = PriceDPs;
        foreach (var o in reached)
        {
            double e1 = _sapBuyEntry[o.Id];
            double? slPips = o.StopLossPips, tpPips = o.TakeProfitPips;
            string lbl = o.Label;
            double units = o.VolumeInUnits;
            _sapBuyEntry.Remove(o.Id);
            CancelPendingOrder(o);
            double d = SapDelta;
            var res = ExecuteMarketOrder(TradeType.Buy, SymbolName, units, lbl, stopLossPips: null, takeProfitPips: null);
            if (!res.IsSuccessful || res.Position == null)
            {
                _sapRecovFailed++;
                Print("SAP | {0} | recovery {1}: the one-minute ask {2} reached its entry {3} - {4} units at market FAILED: {5}", dk(), lbl,
                      ask1.ToString("0.#####", CultureInfo.InvariantCulture), e1, units, res.Error);
                continue;
            }
            _sapRecovBought++;
            _sapBuySeen.Add(res.Position.Id);
            SapRecordPaid(res.Position, d);
            double fill1 = Math.Round(res.Position.EntryPrice - d, dps);
            if (slPips.HasValue) res.Position.ModifyStopLossPrice(Math.Round(fill1 - Math.Round(slPips.Value, 1) * Symbol.PipSize, dps));
            double tp = tpPips.HasValue ? Math.Round(fill1 + Math.Round(tpPips.Value, 1) * Symbol.PipSize, dps) : 0;
            if (tpPips.HasValue) SetTarget(res.Position, tp);
            Print("SAP | {0} | recovery {1}: the one-minute ask {2} reached its entry {3} - bought {4} units at market at {5} (one-minute fill {6}); stop-loss {7}, {8}",
                  dk(), lbl, ask1.ToString("0.#####", CultureInfo.InvariantCulture), e1, units, res.Position.EntryPrice, fill1,
                  res.Position.StopLoss.HasValue ? res.Position.StopLoss.Value.ToString("0.#####", CultureInfo.InvariantCulture) : "(none)",
                  tpPips.HasValue ? "take-profit " + tp.ToString("0.#####", CultureInfo.InvariantCulture) : "no take-profit yet (it waits for the first leg)");
        }
    }

    private void PlaceRecovOrders(TradeType type, double totalUnits,
                                   double entry, string lblPrimary, string lblSecondary,
                                   double sl, double tp)
    {
        if (MarginWarning) WarnIfMarginShort(totalUnits);
        double capUnits = MaxRecovLots > 0
            ? Symbol.NormalizeVolumeInUnits(Symbol.QuantityToVolumeInUnits(MaxRecovLots), RoundingMode.Down) : 0;
        if (capUnits > 0 && totalUnits > capUnits)
        {
            double primary  = capUnits;
            var    later    = new List<double>();
            double left     = totalUnits - capUnits;
            while (left > capUnits + 1e-9) { later.Add(capUnits); left -= capUnits; }
            double residual = Symbol.NormalizeVolumeInUnits(left, RoundingMode.Down);
            if (residual >= Symbol.VolumeInUnitsMin) later.Add(residual);
            bool   many     = later.Count > 1;

            bool pastEntry = type == TradeType.Buy ? entry + SapSafetyNow <= Symbol.Ask : entry >= Symbol.Bid;
            bool restFirst = SplitOrder == SplitOrderOption.Rest_First_So_Largest_Fills_First && !pastEntry
                             && later.Count > 0;
            if (restFirst)
                for (int k = later.Count - 1; k >= 0; k--)
                    SafePlaceOrder(type, later[k], entry, lblSecondary, sl, tp, SecondLegWaits);
            SafePlaceOrder(type, primary,  entry, lblPrimary,   sl, tp);
            if (!restFirst)
                foreach (var v in later)
                    SafePlaceOrder(type, v, entry, lblSecondary, sl, tp, SecondLegWaits);
            if (restFirst && !many)
                Print("{0} | Split Recovery = Rest_First: {1} placed before {2}, so cTrader fills {2} first", dk(), lblSecondary, lblPrimary);
            else if (restFirst)
                Print("{0} | Split Recovery = Rest_First: the {1} later orders {2} placed before {3}, so cTrader fills {3} first", dk(), later.Count, lblSecondary, lblPrimary);
            _secondLegTPDist = Math.Abs(tp - entry);
            _secondLegTP     = 0;

            if (!many)
                Print("{0} | SPLIT RECOVERY: {1} units → primary={2} ({3}) + residual={4} ({5})",
                      dk(), totalUnits, primary, lblPrimary, residual, lblSecondary);
            else
                Print("{0} | SPLIT RECOVERY: {1} units → {2} orders: primary={3} ({4}) + {5} ({6} each)",
                      dk(), totalUnits, later.Count + 1, primary, lblPrimary, string.Join(" + ", later), lblSecondary);
            if (SecondLegWaits)
                Print("{0} | Second Recovery Leg Take-Profit = After_First_Leg_Closes: {1} has no take-profit until {2} has closed", dk(), lblSecondary, lblPrimary);
        }
        else
        {
            SafePlaceOrder(type, totalUnits, entry, lblPrimary, sl, tp);
        }
    }

    private void AdjustRecovTPForSlippage()
    {
        if (SlippageRecoveryMode != 1) return;
        int dps = PriceDPs;
        foreach (var pos in Positions)
        {
            if (pos.SymbolName != SymbolName) continue;

            bool isBuy = (pos.Label == LBL_RBUY || pos.Label == LBL_RBUY2);
            if (!isBuy && pos.Label != LBL_RSELL && pos.Label != LBL_RSELL2) continue;
            if (SecondLegWaits && (pos.Label == LBL_RBUY2 || pos.Label == LBL_RSELL2)) continue;

            double actualEntry   = pos.EntryPrice;
            double expectedEntry = isBuy ? _rBuyEntry  : _rSellEntry;
            double slPrice       = isBuy ? _rBuySL     : _rSellSL;

            bool slipped = isBuy
                ? actualEntry > expectedEntry
                : actualEntry < expectedEntry;
            if (!slipped) continue;

            double newSLDist = Math.Abs(actualEntry - slPrice);
            double newTP = isBuy
                ? Math.Round(actualEntry + Math.Round(RecovTPK * newSLDist, dps), dps)
                : Math.Round(actualEntry - Math.Round(RecovTPK * newSLDist, dps), dps);

            SetTarget(pos, newTP);
            Print("SlippageAdj Mode1: {0} entry {1:F2}→{2:F2}, newTP={3:F2}",
                  pos.Label, expectedEntry, actualEntry, newTP);
        }
    }

    private void CheckBarCloseTP()
    {
        if (_zoneBars.Count < 2) return;
        double barClose = _zoneBars[_zoneBars.Count - 2].Close;

        var toClose = new System.Collections.Generic.List<Position>();
        foreach (var pos in Positions)
        {
            if (pos.SymbolName != SymbolName) continue;
            if      (pos.Label == LBL_BUY   && barClose >= _normBuyTP)   toClose.Add(pos);
            else if (pos.Label == LBL_SELL   && barClose <= _normSellTP)  toClose.Add(pos);
            else if (pos.Label == LBL_RBUY   && barClose >= _rBuyTP)      toClose.Add(pos);
            else if (pos.Label == LBL_RSELL  && barClose <= _rSellTP)     toClose.Add(pos);
            else if (pos.Label == LBL_RBUY2  && barClose >= _rBuyTP)      toClose.Add(pos);
            else if (pos.Label == LBL_RSELL2 && barClose <= _rSellTP)     toClose.Add(pos);
        }
        foreach (var pos in toClose)
        {
            Print("BarCloseTP: closing {0} — bar close {1:F2} reached TP",
                  pos.Label, barClose);
            ClosePosition(pos);
        }
    }

    private PendingOrder SafePlaceOrder(TradeType type, double volumeUnits, double entry,
                                        string label, double slPrice, double tpPrice, bool noTP = false)
    {
        double safety = SapSafetyNow;
        double oneMinEntry = entry;
        if (type == TradeType.Buy && safety > 0) entry = Math.Round(entry + safety, PriceDPs);
        bool stopIsValid = (type == TradeType.Buy)
            ? (entry > Symbol.Ask)
            : (entry < Symbol.Bid);

        bool skipTP  = UseBarCloseTakeProfit || noTP || HoldMode;
        if (HoldMode)
        {
            if (noTP) _holdPendingTPPips.Remove(label);
            else      _holdPendingTPPips[label] = Math.Abs(tpPrice - entry) / Symbol.PipSize;
        }
        double slPips = Math.Abs(oneMinEntry - slPrice) / Symbol.PipSize;
        double tpPips = skipTP ? 0 : Math.Abs(tpPrice - oneMinEntry) / Symbol.PipSize;

        if (stopIsValid)
        {
            var stopResult = PlaceStopOrder(type, SymbolName, volumeUnits, entry, label,
                                            stopLossPips: slPips,
                                            takeProfitPips: skipTP ? (double?)null : tpPips);
            if (stopResult.IsSuccessful)
            {
                if (SAP && type == TradeType.Buy && stopResult.PendingOrder != null) _sapBuyEntry[stopResult.PendingOrder.Id] = oneMinEntry;
                return stopResult.PendingOrder;
            }

            Print("Stop rejected for {0} ({1}) — falling back to market order",
                  label, stopResult.Error);
        }
        else
        {
            Print("Price past stop entry {0:F2} for {1} (Ask={2:F2} Bid={3:F2}) — executing market order",
                  entry, label, Symbol.Ask, Symbol.Bid);
        }

        var mktResult = ExecuteMarketOrder(type, SymbolName, volumeUnits, label,
                                           stopLossPips: null, takeProfitPips: null);
        if (mktResult.IsSuccessful && mktResult.Position != null)
        {
            mktResult.Position.ModifyStopLossPrice(slPrice);
            if (!skipTP)
                mktResult.Position.ModifyTakeProfitPrice(tpPrice);
            else if (HoldMode && !noTP)
                SetTarget(mktResult.Position, tpPrice);
            Print("Market order filled for {0} — SL set to {1:F2}, TP set to {2:F2}",
                  label, slPrice, tpPrice);
            if (type == TradeType.Sell) SapArmSell(mktResult.Position);
            else if (SAP) { _sapBuySeen.Add(mktResult.Position.Id); SapRecordPaid(mktResult.Position, SapDelta); }
        }
        else
        {
            Print("Market order FAILED for {0}: {1}", label, mktResult.Error);
        }

        return null;
    }

    private void CheckBarCloseEntry()
    {
        if (_state != State.WaitingFill || !_placed || _had22) return;
        if (HasOpen(LBL_BUY) || HasOpen(LBL_SELL)) return;

        int eetMin = Server.Time.Hour * 60 + Server.Time.Minute;
        if (eetMin >= _closeTotalMin) return;

        if (_confirmBars.Count < 2) return;
        var bar   = _confirmBars[_confirmBars.Count - 2];
        double cl = bar.Close;

        Print("{0} | BarClose check: {1} bar closed at {2:F2}  (BUY entry≥{3:F2}  SELL entry≤{4:F2})",
              dk(), ConfirmTimeFrame, cl, _normBuyEntry, _normSellEntry);

        if (_dayPlaceBuy && cl >= _normBuyEntry)
        {
            Print("{0} | CANDLE CONFIRM BUY — close {1:F2} ≥ entry {2:F2}",
                  dk(), cl, _normBuyEntry);
            var res = ExecuteMarketOrder(TradeType.Buy, SymbolName, _normUnits,
                                         LBL_BUY, stopLossPips: null, takeProfitPips: null);
            if (res.IsSuccessful && res.Position != null)
            {
                if (FillStops)
                    SetStopsFromFill(res.Position, true);
                else
                {
                    res.Position.ModifyStopLossPrice(_normBuySL);
                    if (!UseBarCloseTakeProfit)
                        SetTarget(res.Position, _normBuyTP);
                }
                UseActualStopForRecovery(TradeType.Sell, LBL_BUY);
                PlaceRecovOrders(TradeType.Sell, _recovUnits, _rSellEntry,
                                LBL_RSELL, LBL_RSELL2, _rSellSL, _rSellTP);
                _normDir        = "BUY";
                _normPositionId = res.Position.Id;
                _state          = State.NormOpen;
            }
            return;
        }

        if (_dayPlaceSell && cl <= _normSellEntry)
        {
            Print("{0} | CANDLE CONFIRM SELL — close {1:F2} ≤ entry {2:F2}",
                  dk(), cl, _normSellEntry);
            var res = ExecuteMarketOrder(TradeType.Sell, SymbolName, _normUnits,
                                         LBL_SELL, stopLossPips: null, takeProfitPips: null);
            if (res.IsSuccessful && res.Position != null)
            {
                if (FillStops)
                    SetStopsFromFill(res.Position, false);
                else
                {
                    res.Position.ModifyStopLossPrice(_normSellSL);
                    if (!UseBarCloseTakeProfit)
                        SetTarget(res.Position, _normSellTP);
                }
                UseActualStopForRecovery(TradeType.Buy, LBL_SELL);
                PlaceRecovOrders(TradeType.Buy, _recovUnits, _rBuyEntry,
                                LBL_RBUY, LBL_RBUY2, _rBuySL, _rBuyTP);
                _normDir        = "SELL";
                _normPositionId = res.Position.Id;
                _state          = State.NormOpen;
            }
        }
    }

    private bool EntryCheckDue()
    {
        if (EntryCheckTiming == EntryCheckTimingOption.Every_Price) return true;
        var t = Server.Time;
        var minute = new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, 0);
        if (minute == _lastEntryCheckMinute) return false;
        _lastEntryCheckMinute = minute;
        return true;
    }

    private void CheckPriceEntry()
    {
        if (_state != State.WaitingFill || !_placed || _had22) return;
        if (HasOpen(LBL_BUY) || HasOpen(LBL_SELL)) return;
        int eetMin = Server.Time.Hour * 60 + Server.Time.Minute;
        if (eetMin >= _closeTotalMin) return;
        bool buy  = _dayPlaceBuy && OneMinAsk >= _pcBuyLevel;
        bool sell = !buy && _dayPlaceSell && Symbol.Bid <= _pcSellLevel;
        if (!buy && !sell) return;
        Print("{0} | PRICE CHECK {1} - the {2} {3} is {4} the entry level {5}",
              dk(), buy ? "BUY" : "SELL", buy ? (SAP ? "one-minute ask (the bid + the one-minute spread)" : "ask") : "bid", buy ? OneMinAsk : Symbol.Bid, buy ? "at or above" : "at or below",
              buy ? _pcBuyLevel : _pcSellLevel);
        var res = ExecuteMarketOrder(buy ? TradeType.Buy : TradeType.Sell, SymbolName, _normUnits,
                                     buy ? LBL_BUY : LBL_SELL, stopLossPips: null, takeProfitPips: null);
        if (!res.IsSuccessful || res.Position == null)
        {
            Print("{0} | PRICE CHECK market order FAILED: {1} - trying again at the next price", dk(), res.Error);
            return;
        }
        if (buy) SapRecordPaid(res.Position, SapDelta);
        if (FillStops)
            SetStopsFromFill(res.Position, buy);
        else
        {
            res.Position.ModifyStopLossPrice(buy ? _normBuySL : _normSellSL);
            if (!UseBarCloseTakeProfit)
                SetTarget(res.Position, buy ? _normBuyTP : _normSellTP);
            if (!buy) SapArmSell(res.Position);
        }
        if (buy)
        {
            UseActualStopForRecovery(TradeType.Sell, LBL_BUY);
            PlaceRecovOrders(TradeType.Sell, _recovUnits, _rSellEntry, LBL_RSELL, LBL_RSELL2, _rSellSL, _rSellTP);
        }
        else
        {
            UseActualStopForRecovery(TradeType.Buy, LBL_SELL);
            PlaceRecovOrders(TradeType.Buy, _recovUnits, _rBuyEntry, LBL_RBUY, LBL_RBUY2, _rBuySL, _rBuyTP);
        }
        _normDir        = buy ? "BUY" : "SELL";
        _normPositionId = res.Position.Id;
        _state          = State.NormOpen;
    }

    private void SetStopsFromFill(Position p, bool isBuy)
    {
        int    dps = PriceDPs;
        double sd  = _fillStopPips * Symbol.PipSize, td = _fillTPPips * Symbol.PipSize;
        double fill = isBuy ? p.EntryPrice - SapDelta : p.EntryPrice;
        double sl  = Math.Round(isBuy ? fill - sd : fill + sd, dps);
        double tp  = Math.Round(isBuy ? fill + td : fill - td, dps);
        p.ModifyStopLossPrice(sl);
        if (!UseBarCloseTakeProfit)
            SetTarget(p, tp);
        if (isBuy) { _normBuySL  = sl; _normBuyTP  = tp; }
        else       { _normSellSL = sl; _normSellTP = tp; }
        Print("{0} | The_Fill: {1} filled at {2} - stop-loss {3} ({4} pips), take-profit {5} ({6} pips)",
              dk(), isBuy ? "BUY" : "SELL", p.EntryPrice, sl, _fillStopPips, tp, _fillTPPips);
        if (!isBuy)
            NudgeSellTakeProfits();
        if (SAP && isBuy)
            Print("SAP | {0} | BUY: the one-minute fill {1} (the real fill {2} - the extra spread {3}); its stop-loss and take-profit are measured from it",
                  dk(), Math.Round(fill, dps), p.EntryPrice, SapDelta);
        if (!isBuy) SapArmSell(p);
    }
    private void SetStopsFromFill(string label, bool isBuy)
    {
        foreach (var p in Positions)
            if (p.SymbolName == SymbolName && p.Label == label && !_carryOverPositionIds.Contains(p.Id))
            {
                SetStopsFromFill(p, isBuy);
                return;
            }
    }

    private void ManageSecondLeg()
    {
        for (int k = 0; k < 2; k++)
        {
            string l1 = k == 0 ? LBL_RBUY : LBL_RSELL, l2 = k == 0 ? LBL_RBUY2 : LBL_RSELL2;
            Position first = null;
            var seconds = new List<Position>();
            foreach (var p in Positions)
            {
                if (p.SymbolName != SymbolName || _carryOverPositionIds.Contains(p.Id)) continue;
                if (p.Label == l1) first = p;
                else if (p.Label == l2) seconds.Add(p);
            }
            if (first != null && TargetOf(first).HasValue) _secondLegTP = TargetOf(first).Value;
            foreach (var second in seconds)
            {
            if (first != null || TargetOf(second).HasValue) continue;
            bool   isBuy = second.TradeType == TradeType.Buy;
            double tp    = _secondLegTP > 0 ? _secondLegTP
                         : Math.Round(isBuy ? second.EntryPrice + _secondLegTPDist : second.EntryPrice - _secondLegTPDist, PriceDPs);
            string firstLeg = _secondLegTP > 0
                ? "the first leg has closed"
                : "the first leg is not open and the bot never saw it open (refused by the broker, for example for margin, or filled and closed between two prices)";
            if (isBuy ? Symbol.Bid >= tp : OneMinAsk <= tp)
            {
                Print("{0} | SECOND LEG {1}: {2}, and the price {3} is already at or past the take-profit {4} - closed at market",
                      dk(), l2, firstLeg, isBuy ? Symbol.Bid : OneMinAsk, tp);
                ClosePosition(second);
            }
            else
            {
                SetTarget(second, tp);
                Print("{0} | SECOND LEG {1}: {2} - take-profit set to {3}", dk(), l2, firstLeg, tp);
            }
            }
        }
    }

    private void NudgeSellTakeProfits()
    {
        if (HoldMode) return;
        if (!SellTPExactTouch) return;
        double tick = Symbol.TickSize > 0 ? Symbol.TickSize : Symbol.PipSize;
        int    dps  = PriceDPs;
        foreach (var p in Positions)
        {
            if (p.SymbolName != SymbolName || p.TradeType != TradeType.Sell || !p.TakeProfit.HasValue) continue;
            if (p.Label != LBL_SELL && p.Label != LBL_RSELL && p.Label != LBL_RSELL2) continue;
            double tp = p.TakeProfit.Value, onTick = Math.Round(tp, dps);
            if (Math.Abs(tp - onTick) > tick * 0.05) continue;
            double from;
            if (_tpMovedFrom.TryGetValue(p.Id, out from) && from == onTick) continue;
            double target = onTick + tick * 0.1;
            if (Symbol.Ask <= target) continue;
            _tpMovedFrom[p.Id] = onTick;
            p.ModifyTakeProfitPrice(target);
            double held = p.TakeProfit.HasValue ? p.TakeProfit.Value : double.NaN;
            Print("{0} | SELL TAKE-PROFIT {1}: moved up a tenth of a tick so an exact touch counts - asked {2}, cTrader holds {3}{4}",
                  dk(), p.Label, target.ToString("0.#####", CultureInfo.InvariantCulture), held.ToString("0.#####", CultureInfo.InvariantCulture),
                  Math.Abs(held - target) < tick * 0.01 ? "" : " (not kept - nothing changes for this trade)");
        }
    }

    private string dk()
        => Server.Time.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private DateTime BarToEET(DateTime barTime)
    {
        if (BarsInUTC != BarTimestampOption.Yes) return barTime;
        return barTime.AddHours(EETHoursOffset());
    }

    private int EETHoursOffset()
    {
        var t           = Server.Time;
        var springFwd   = LastSun(t.Year,  3).AddHours(2);
        var fallBack    = LastSun(t.Year, 10).AddHours(3);
        return (t >= springFwd && t < fallBack) ? 3 : 2;
    }

    private static DateTime LastSun(int y, int m)
    {
        var d = new DateTime(y, m, DateTime.DaysInMonth(y, m));
        while (d.DayOfWeek != DayOfWeek.Sunday) d = d.AddDays(-1);
        return d;
    }

    private double GetZoneHigh()
    {
        int    winStart = _zoneStartTotalMin, winEnd = _zoneEndTotalMin;
        DateTime todayEET = Server.Time.Date;
        double high = 0;
        for (int i = _zoneBars.Count - 1; i >= 0; i--)
        {
            var t = BarToEET(_zoneBars[i].OpenTime);
            if (t.Date < todayEET) break;
            int m = t.Hour * 60 + t.Minute;
            if (m >= winStart && m <= winEnd)
                if (_zoneBars[i].High > high) high = _zoneBars[i].High;
        }
        return high;
    }

    private double GetZoneLow()
    {
        int    winStart = _zoneStartTotalMin, winEnd = _zoneEndTotalMin;
        DateTime todayEET = Server.Time.Date;
        double low = 0;
        for (int i = _zoneBars.Count - 1; i >= 0; i--)
        {
            var t = BarToEET(_zoneBars[i].OpenTime);
            if (t.Date < todayEET) break;
            int m = t.Hour * 60 + t.Minute;
            if (m >= winStart && m <= winEnd)
                if (_zoneBars[i].Low < low || low == 0) low = _zoneBars[i].Low;
        }
        return low;
    }

    private HashSet<string> _d2Days = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    // CheckDRules - once a day at the order time, when the D-rules decide: D2 (a listed date) and D1 (the night
    // range) can skip the day. One Log line either way.
    private void CheckDRules(string todayStr)
    {
        _dRulesCheckedToday = true;
        if (D2On && _d2Days.Contains(todayStr))
        {
            Print("{0} | {1} | D2: a listed date - NO ORDERS TODAY (Trading Days = {2})", BotVersion, todayStr, DaysSource);
            _dRulesSkipToday = true;
        }
        if (!D1On) return;
        DateTime todayEET = Server.Time.Date;
        double hi = 0, lo = 0;
        int n = 0;
        DateTime first = todayEET, last = todayEET;
        for (int i = _zoneBars.Count - 1; i >= 0; i--)
        {
            var t = BarToEET(_zoneBars[i].OpenTime);
            if (t.Date < todayEET) break;
            if (t.Date > todayEET) continue;
            if (t.Hour * 60 + t.Minute >= _zoneStartTotalMin) continue;
            if (n == 0 || _zoneBars[i].High > hi) hi = _zoneBars[i].High;
            if (n == 0 || _zoneBars[i].Low < lo) lo = _zoneBars[i].Low;
            if (n == 0) last = t;
            first = t;
            n++;
        }
        if (n == 0)
        {
            Print("{0} | {1} | D1 night range: no one-minute candle before the zone start today - D1 cannot judge, the day is traded", BotVersion, todayStr);
            return;
        }
        double range = Math.Round(hi - lo, Symbol.Digits);
        double zh = GetZoneHigh(), zl = GetZoneLow();
        double price = (zh > 0 && zl > 0) ? (zh + zl) / 2 : Symbol.Bid;
        double pct = price > 0 ? 100.0 * range / price : 0;
        bool overUsd = range > D1MaxUsd, overPct = pct > D1MaxPct;
        bool both = D1Unit == NightRangeUnit.Both_Limits;
        bool inUsd = D1Unit == NightRangeUnit.Dollars;
        bool skip = both ? (overUsd || overPct) : inUsd ? overUsd : overPct;
        string dayEnd = skip ? " - NO ORDERS TODAY (D1, Trading Days = " + DaysSource + ")" : " - the day is traded";
        string msg = both
            ? string.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | D1 night range {2:F2} $ ({3:F3} % of the price {4:F2}), candles {5:HH:mm}-{6:HH:mm} ({7}), high {8:F2} low {9:F2}: {10} the limits {11:F2} $ or {12:F2} % (Both_Limits; above {11:F2} $: {13}, above {12:F2} %: {14}){15}",
                BotVersion, todayStr, range, pct, price, first, last, n, hi, lo, skip ? "ABOVE" : "not above", D1MaxUsd, D1MaxPct,
                overUsd ? "yes" : "no", overPct ? "yes" : "no", dayEnd)
            : string.Format(CultureInfo.InvariantCulture,
                "{0} | {1} | D1 night range {2:F2} $ ({3:F3} % of the price {4:F2}), candles {5:HH:mm}-{6:HH:mm} ({7}), high {8:F2} low {9:F2}: {10} the limit {11}{12}",
                BotVersion, todayStr, range, pct, price, first, last, n, hi, lo, skip ? "ABOVE" : "not above",
                inUsd ? string.Format(CultureInfo.InvariantCulture, "{0:F2} $", D1MaxUsd) : string.Format(CultureInfo.InvariantCulture, "{0:F2} %", D1MaxPct),
                dayEnd);
        Print("{0}", msg);
        if (skip) _dRulesSkipToday = true;
    }

    // OnStop - runs when the bot stops: it closes and cancels as the session close does (the same choice).
    protected override void OnStop()
    {
        if (SAP)
            Print("SAP summary: sells closed at the one-minute take-profit {0}, at the one-minute stop-loss {1}; recovery buy orders bought at market {2}, failed {3}; safety orders {4}",
                  _sapTPCloses, _sapSLCloses, _sapRecovBought, _sapRecovFailed, _sapRealSpreadSeen ? "used (a spread other than the one-minute one was seen)" : "not used (every price had the one-minute spread)");
        if (HoldMode)
            Print("HOLD summary: {0} target(s) reached; closed at the next minute's first price {1}, closed at once {2}, the rest by the stop at the target or the session close",
                  _holdReachedCount, _holdClosedNextMinute, _holdClosedAtOnce);
        if (MarginWarning)
            Print("MARGIN WARNING summary: {0} day(s) on which the money would not hold the full recovery{1}", _marginWarnDays.Count,
                  _marginWarnDays.Count > 0 ? ": " + string.Join(", ", _marginWarnDays) : "");
        CloseAll(); CancelAllPending();
    }
}
