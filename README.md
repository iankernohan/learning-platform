# Personal Learning & Retention Platform

See [ROADMAP.md](ROADMAP.md) for the MVP delivery sequence and foundation plan.

## Backend development

The backend targets .NET 10. `global.json` selects the latest installed .NET 10 feature band from SDK 10.0.100 onward; the solution was scaffolded and verified with SDK 10.0.404.

The solution is a modular monolith:

- `src/PersonalLearning.Api` is the ASP.NET Core HTTP host and composition root.
- `src/PersonalLearning.Application` contains application use cases and references Domain.
- `src/PersonalLearning.Domain` contains framework-independent domain code.
- `src/PersonalLearning.Infrastructure` contains external and persistence adapters and references Application and Domain.
- `tests/PersonalLearning.UnitTests` references Application and Domain.
- `tests/PersonalLearning.IntegrationTests` is the home for cross-project tests through the API boundary.

From the repository root, run:

```sh
dotnet restore
dotnet build --no-restore
dotnet test
dotnet format --verify-no-changes
```

The initial test projects contain deterministic runner-wiring smoke tests only; they require neither secrets nor paid services.
