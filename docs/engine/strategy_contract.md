# Strategy Contract

**Status:** Draft · **Owner:** Engine

A strategy contract is the only thing an agent can submit to the engine. It is a declarative, serializable description of *when* to enter and exit a position and *how much* to trade. The engine checks it against the schema, backtests it, and only then runs it live.

## Goals

- **Flexible enough** for agents to express real ideas (combine indicators, use thresholds and crossovers, set stops).
- **Strict enough** that the engine can validate it before running and never crash on it.
- **Deterministic.** The same contract over the same bars always gives the same signals, in backtest and live.
- **Auditable.** Every trade can be traced back to the contract, and the version of it, that caused it.

## Non-goals (v1)

- Running arbitrary code or scripts from agents.
- Multi-leg or options strategies, short selling, and portfolio-level rebalancing.
- Intraday timeframes (blocked on the Parquet rewrite; see [Known Issues](./known_issues.md)).

## Shape

```json
{
  "schemaVersion": 1,
  "id": "rsi-meanrev-aapl-001",
  "name": "RSI mean reversion",
  "rationale": "Agent's explanation, stored for audit; never executed.",
  "symbols": ["AAPL"],
  "timeFrame": "Daily",
  "side": "Long",
  "entry": {
    "type": "all",
    "conditions": [
      { "type": "compare", "left": { "indicator": "Rsi", "period": 14 }, "op": "lt", "right": { "value": 30 } },
      { "type": "compare", "left": { "price": "Close" }, "op": "gt", "right": { "indicator": "Sma", "period": 200 } }
    ]
  },
  "exit": {
    "type": "any",
    "conditions": [
      { "type": "compare", "left": { "indicator": "Rsi", "period": 14 }, "op": "gt", "right": { "value": 55 } }
    ]
  },
  "risk": {
    "sizing": { "type": "percentOfEquity", "value": 0.05 },
    "stopLossPct": 0.04,
    "takeProfitPct": 0.10,
    "maxBarsInTrade": 20
  },
  "expiresAtUtc": "2027-03-01T00:00:00Z"
}
```

### Building blocks

**Operands** (values that resolve to a number for a bar, or to *no value*):

| Operand | Example | Notes |
| --- | --- | --- |
| Constant | `{ "value": 30 }` | |
| Price field | `{ "price": "Close" }` | `Open`, `High`, `Low`, `Close`, `Volume` |
| Indicator | `{ "indicator": "Rsi", "period": 14 }` | Only indicators the engine supports (`IndicatorType`). The period is set per use, not globally. |
| Lookback | `{ "indicator": "Sma", "period": 20, "offset": 1 }` | `offset` = how many bars back. Defaults to 0. |

**Conditions** (a tree of nodes that evaluates to true or false):

| Node | Meaning |
| --- | --- |
| `compare` | `left op right`, with `op` one of `lt`, `lte`, `gt`, `gte` |
| `crossesAbove` / `crossesBelow` | `left` was ≤ / ≥ `right` on the previous bar and is > / < `right` now |
| `all` / `any` | Logical AND / OR over child conditions |
| `not` | Negates one child |

In .NET these map naturally to `abstract record` hierarchies serialized with `[JsonPolymorphic]` / `[JsonDerivedType]` on the `type` discriminator. That keeps unknown node types a deserialization error rather than a runtime surprise.

## Evaluation rules

These rules matter more than the shape. They are what make backtest and live behave the same.

1. **Evaluate on bar close.** Conditions are checked once per completed bar of the contract's `timeFrame`.
2. **Fill on the next bar's open.** A signal on bar *t* fills at the open of bar *t+1*, both in backtest and live. This prevents look-ahead bias.
3. **"No value" is not zero.** During warm-up, an indicator has no value yet. Any comparison involving a missing value is **false**. (The current `IndicatorService` returns `0` here; it must be fixed first.)
4. **Exits come before entries.** On each bar, check the stop-loss, take-profit, `maxBarsInTrade` and exit conditions first. A stop-loss is hit if the bar's low reaches it. If both the stop and the target fall within one bar, assume the **stop** filled (the conservative choice).
5. **One position per symbol per strategy.** Entry signals are ignored while a position is open.
6. **The evaluator is pure.** It takes `(contract, bars, position state)` and returns signals. It does no I/O and does not read the clock. Backtester and live watcher wrap it; they never re-implement it.

## Validation (before any backtest)

Reject the contract, and return the reason to the agent, if:

- `schemaVersion` is not supported or the JSON doesn't deserialize.
- A symbol is unknown or not tradable, or there are more symbols than the configured maximum.
- An indicator is unsupported, a period is outside allowed bounds, or a condition tree is deeper or larger than its limits.
- There is no exit path at all (no exit condition, stop, target or `maxBarsInTrade`).
- Sizing exceeds the risk module's per-position cap, or `expiresAtUtc` is in the past or too far out.

## Backtest gate (outline)

Covered in detail in the backtester design. In summary:

- **Walk-forward.** Agents may see results only for the in-sample window. The out-of-sample window is hidden and used once for the final pass/fail.
- **Pass criteria** (configurable): minimum number of trades, maximum drawdown, minimum Sharpe ratio or profit factor, and out-of-sample performance not much worse than in-sample.
- **Costs.** Model commission and slippage from day one, even as rough constants.
- **Iteration budget.** Each agent session gets a limited number of backtests, to prevent brute-force overfitting.

## Versioning and lifecycle

- Contracts are **immutable** once submitted. Any change is a new `id`, or the same `id` with a new revision.
- States: `Submitted → Validated → Backtested (Passed | Failed) → Active → Expired | Stopped`.
- Every order carries the contract `id` and revision in its `ClientOrderId`, for tracing.

## Open questions

- **Conflicting signals.** When several active strategies want buying power at once, who gets it? First come first served, or a priority/confidence score?
- **Manual trades.** Should a human-submitted strategy also have to pass the backtest gate? (Proposed for v1: yes, everything goes through the gate.)
- **Breaking the feedback loop.** If the validator keeps rejecting strategies, the agents may loop forever. This needs a retry cap and a "no trade" outcome.
- **Indicator parameters.** Indicators beyond RSI and SMA (EMA, MACD, ATR, Bollinger Bands) are needed to make agents useful. Which ones, and with what parameters?
- **Learning from losses.** What should a post-mortem contain so agents can actually improve on a failed live trade?
