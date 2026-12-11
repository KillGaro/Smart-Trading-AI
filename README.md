# Smart Trading AI

A Windows desktop application for Binance market analysis, demo trading, and risk-controlled automated trading.

> **Safety first:** the initial application is an analysis and architecture scaffold. Live order execution is not enabled. Never commit API keys, Cloudflare tokens, account credentials, or other secrets.

## Planned capabilities

- Russian-language Windows desktop interface.
- Binance Spot and USDⓈ-M Futures market data.
- Market-wide symbol discovery and staged scanning.
- Cloudflare Workers AI-assisted analysis.
- Analysis-only, approval-required, and automated modes.
- Separate Spot Demo, Futures Demo, Spot Real, and Futures Real environments.
- Risk limits, audit log, emergency stop, and local encrypted secret storage.

## Technology

- C# / .NET 10 / WPF
- SQLite
- Binance REST and WebSocket APIs
- Cloudflare Workers AI
- xUnit
- GitHub Actions

## Current status

The first milestone establishes the solution structure, dashboard shell, configuration models, local storage abstraction, and CI build. Exchange connectivity and order execution will be added in later milestones, starting with read-only market data and demo environments.

## Build

On Windows with the .NET 10 SDK:

```powershell
dotnet restore
dotnet build SmartTrading.sln -c Release
dotnet test SmartTrading.sln -c Release
```

## Security

- Use API keys with withdrawals disabled.
- Keep keys local and encrypted with Windows DPAPI.
- Use separate keys for demo and real environments.
- Do not enable real trading until demo behavior and risk controls have been independently verified.

## License

TBD.
