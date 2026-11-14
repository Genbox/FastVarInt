# Development

## Project structure

- `Src/FastVarInt`: the library. Folders match namespaces, except `Polyfills`.
  - `Abstracts`: interfaces and their extension methods.
  - `Value`: codecs for one integer at a time.
  - `Block`: codecs for arrays.
  - `Helpers`: internal helpers.
  - `Polyfills`: newer .NET members for netstandard2.0. The types are `[Embedded]`, so `InternalsVisibleTo` does not expose them.
- `Src/FastVarInt.Tests`: xUnit tests.
- `Src/FastVarInt.Benchmarks`: BenchmarkDotNet suites.
- `Src/FastVarInt.Examples`: sample round trips.

## Build, test and benchmark

The repository uses [Genbox.Sdk](https://github.com/Genbox/Sdk).

```
dotnet Build.cs -- build
dotnet Build.cs -- test
dotnet Build.cs -- test --configuration Debug
dotnet Build.cs -- pack
dotnet Build.cs -- benchmark
dotnet run --project Src/FastVarInt.Examples -c Release
dotnet run --project Src/FastVarInt.Benchmarks -c Release -- --filter "*Integer*"
```

Tests run in Release by default, against the net10.0 build. After changing code that differs between frameworks, also test the others:

```
dotnet test --project Src/FastVarInt.Tests/FastVarInt.Tests.csproj -p:LibraryFramework=netstandard2.0
```

## Conventions

- Changing the bytes an encoder writes, or what a decoder accepts, is a breaking change.
- Debug builds use checked arithmetic, so truncate explicitly.
- Ported code has a header naming the upstream revision and an entry in `THIRD-PARTY-NOTICES.txt`. If its license sets conditions, add the license text there and update the package license expression.
- Update the README when public behavior changes.

## Tests

- A bug fix comes with a test that fails without it.
- Do not add tests that only check argument validation, property assignment or forwarding.
- Expected values are in `Src/FastVarInt.Tests/Vectors`, and each file names its sources. Never paste FastVarInt's own output into them.
