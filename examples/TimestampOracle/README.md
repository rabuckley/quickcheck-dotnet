# A timestamp oracle with QuickCheck

Shift an instant by a whole number of 24-hour days without losing precision.
This example is about elapsed time, not calendar days, time zones or daylight
saving. The contract is about the instant: two different offsets can represent
the same instant.

## Run the example

From the repository root, with the .NET 10 SDK:

```sh
cd examples/TimestampOracle
dotnet build Timestamp.Tests/Timestamp.Tests.csproj -f net10.0 -m:1
dotnet Timestamp.Tests/bin/Debug/net10.0/Timestamp.Tests.dll -showLiveOutput
```

The example is intentionally outside the main solution. Running it does not
require Stryker.

## Check the test itself

The code under test shifts the timestamp using seconds. The property compares
the result's UTC ticks to a reference model: the original UTC ticks plus
`days * TimeSpan.TicksPerDay`. QuickCheck runs that comparison across 256
generated cases with a fixed seed so the demonstration is repeatable.

Two calibration tests run the same property against alternate implementations:

- **Known bad:** round down to the nearest millisecond. QuickCheck falsifies
  the property and shrinks to a zero-day shift with just one 100 ns tick after
  the second. The calibration reruns the failure from replay token
  `20261206:0`. The test passes because it expected the property to fail, not
  because the truncated timestamp was accepted.
- **Known good:** return the correct instant with a different output offset.
  The property still passes, as it should.

## Find gaps with Stryker.NET (optional)

From the repository root:

```sh
cd examples/TimestampOracle
dotnet tool restore
cd Timestamp.Tests
dotnet stryker --config-file stryker-property-only.json
dotnet stryker --config-file stryker-config.json
```

The pinned [Stryker.NET](https://stryker-mutator.io/docs/stryker-net/configuration/)
tool uses its Microsoft Testing Platform runner and changes only
`TimestampShift.cs`. The first run selects only the generated property. The
second adds four explicit limit cases. Neither run selects the calibration
tests.

| Selected tests | Killed | Survived | No coverage | Ignored |
| --- | ---: | ---: | ---: | ---: |
| Generated property alone | 7 | 3 | 1 | 2 |
| Generated property + four limit cases | 11 | 0 | 0 | 2 |

The generator only picked shifts between −366 and +366 days. It never tried
the allowed limits (±3,653) or the first rejected values (±3,654), so it missed
three changes to the guard and never reached the exception. The four targeted
cases closed those gaps without changing the model or the generator. Stryker
ignored two block-removal mutations in both runs. See the JSON report under
`StrykerOutput/` for the individual changes.

The takeaway: use generated cases for breadth, test contract boundaries
deliberately, and use mutation testing to find what the tests still miss.
