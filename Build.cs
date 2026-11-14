#!/usr/bin/env dotnet
// The Builder actions of this repository. Run "dotnet Build.cs -- --help" for the actions and options.
// global.json pins Genbox.Sdk.Build, the SDK that references Builder.
#:sdk Genbox.Sdk.Build

return BuilderHost.Run(args,
[
    new Solution("FastVarInt.slnx", Package.Library("Genbox.FastVarInt")),
    new Test("*.Tests"),
    new Benchmark("FastVarInt.Benchmarks")
]);