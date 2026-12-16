# Project Overview

Proton is an agentic trading engine. AI agents propose trading strategies; a deterministic .NET engine validates them through backtesting and executes the ones that pass through a broker (Alpaca).

Everything runs in **one .NET process**. There is no separate client and no gRPC: the user drives the engine through an in-process REPL, and the agent harness is hosted inside the engine.

> `Proton.Agent/` (Rust) is legacy and pending deletion. It may later return as a read-only observer CLI, but nothing depends on it.

## Principles

- **Agents never touch the broker.** Agents submit strategies to the backtesting gate. Only the engine places orders.
- **Same math everywhere.** Backtesting and live trading share one indicator library and one strategy evaluator, so a strategy behaves the same in both.
- **Strategies, not signals.** Agents submit declarative rules (see [Strategy Contract](./engine/strategy_contract.md)), not "buy now" calls.

## Modules (`Proton.Engine/src`)

| Module | Status | Responsibility |
| --- | --- | --- |
| `Proton.App` | Done | Host entry point. Chains each module's `AddProton*Services(...)`; logging via Serilog. |
| `Proton.Core` | Done | Shared interfaces (`IOrderGateway`, `IMarketDataProvider`, `IBarRepository`, …) and models. |
| `Proton.Repl` | Done | Interactive REPL (Spectre.Console): `help`, `status`, `subscribe`, `unsubscribe`, `exit`. |
| `Proton.Brokers.Alpaca` | Done | Market data, clock, account and order gateway against Alpaca. |
| `Proton.MarketDataIngestion` | Done | Symbol subscriptions, backfill, fan-out of live bars over `Channel<Bar>`. |
| `Proton.Database.Parquet` | Done (daily only) | Historical bar storage; source for backtests. Needs a rewrite for intraday bars. |
| `Proton.Database.Redis` | Done | Hot cache for recent bars. |
| `Proton.Indicators` | Partial | RSI and SMA via `Skender.Stock.Indicators`. |
| `Proton.TradeExecution` | Partial | Submits and cancels orders through `IOrderGateway`. |
| `Proton.Backtesting` | **Stub** | The validation gate. Next priority. |
| Strategy evaluator | Planned | Evaluates a strategy's rules against bars; shared by backtester and live watcher. |
| Strategy watcher | Planned | Runs approved strategies against live bars and raises signals. |
| Risk module | Planned | Position sizing, exposure and drawdown limits, kill switch. |
| Agent harness | Planned | Research → strategy → validator agents that produce strategy contracts. |
| Trade/strategy history | Planned | Persist strategies, backtest results and trades (Postgres or SQLite). |

## Strategy lifecycle

```mermaid
graph TD
    User["User (REPL)"] --> Harness["Agent harness"]
    Harness -->|"Strategy contract (JSON)"| Validate["Schema validation"]
    Validate -->|"invalid"| Harness
    Validate --> BT["Backtester (walk-forward)"]
    PQ[("Parquet bars")] --> BT
    BT -->|"fail + report"| Harness
    BT -->|"pass"| Watcher["Strategy watcher"]
    MDI["Market data ingestion"] -->|"Channel&lt;Bar&gt;"| Watcher
    Alpaca["Alpaca"] --> MDI
    MDI --> PQ
    MDI --> RC[("Redis")]
    Watcher -->|"signal"| Risk["Risk module"]
    Risk -->|"order"| TE["Trade execution"]
    TE --> Alpaca
    TE --> History[("Trade history")]
    History -->|"post-mortem"| Harness
```

The backtester and the watcher both call the **same strategy evaluator**. That is what keeps backtest results honest.

## Roadmap

1. **Strategy contract.** Define the model and JSON schema. ([spec](./engine/strategy_contract.md))
2. **Backtester, first version.** Event-driven loop over daily Parquet bars, using the shared evaluator; `backtest` REPL command; basic metrics.
3. **Walk-forward validation.** In-sample / out-of-sample split and pass/fail thresholds.
4. **Live watcher + risk module.** Run approved strategies on live bars; paper trading only.
5. **Agent harness.** Agents generate contracts, read backtest reports and iterate.
6. **Persistence and feedback.** Store strategies, results and trades; feed post-mortems back to agents.

## Related docs

- [Strategy Contract](./engine/strategy_contract.md)
- [Known Issues](./engine/known_issues.md)
