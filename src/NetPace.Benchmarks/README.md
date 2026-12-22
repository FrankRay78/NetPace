# Benchmarking Instructions

```bash
# Run all benchmarks
dotnet run -c Release

# Run specific benchmark
dotnet run -c Release -- --filter '*Download*'

# Run with JSON export
dotnet run -c Release -- --exporters json

# Run with a filter and memory diagnostics
dotnet run -c Release -- --filter '*' --memory
```
