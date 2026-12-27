using System.Diagnostics;

namespace QuickCheck.Tests;

public sealed class FailureStoreProcessTests
{
    private const string ChildDirectory = "QUICKCHECK_TEST_FAILURE_STORE_DIRECTORY";

    [Fact]
    public async Task Check_ShouldReplayAndShrinkAFailureFromAnotherProcess()
    {
        var values = Generate.Between(1, 100_000);
        var property = Property.ForAll(values, static value => value < 50_000);
        var original = new Replay(2024, 1);

        if (Environment.GetEnvironmentVariable(ChildDirectory) is { } directory)
        {
            var working = Directory.CreateDirectory(Path.Combine(directory, "work"));
            var previous = Environment.CurrentDirectory;
            try
            {
                Environment.CurrentDirectory = working.FullName;
                var options = new CheckOptions { Seed = 42, RunCount = 1 };
                Assert.Equal(PropertyOutcome.Passed, property.Check(options).Outcome);
                Assert.Equal(original, property.Check(new CheckOptions { Seed = original.Seed }).Replay);
                Assert.Empty(working.EnumerateFileSystemInfos());

                var enabled = options with { FailureStore = new FailureStore(directory, "below-limit") };
                var result = property.Check(enabled);
                Assert.True(result.IsFalsified);
                Assert.Equal(original, result.Replay);
                Assert.Equal(values.Sample(count: 2, seed: original.Seed)[original.Run], result.Original.Value);
                Assert.Equal(50_000, result.Minimal.Value);

                Property.ForAll(values, static _ => true).Assert(enabled);
            }
            finally
            {
                Environment.CurrentDirectory = previous;
            }

            return;
        }

        var store = Directory.CreateTempSubdirectory();
        try
        {
            var saved = property.Check(new CheckOptions
            {
                Seed = original.Seed,
                MaxShrinkAttempts = 0,
                FailureStore = new FailureStore(store.FullName, "below-limit")
            });
            Assert.Equal(original, saved.Replay);
            Assert.True(saved.IsFalsified);
            Assert.True(saved.Minimal.Value > 50_000);
            Assert.Single(store.EnumerateFiles("*", SearchOption.AllDirectories));

            await RetryInChildProcess(store.FullName, TestContext.Current.CancellationToken);

            Assert.Empty(store.EnumerateFiles("*", SearchOption.AllDirectories));
        }
        finally
        {
            store.Delete(recursive: true);
        }
    }

    private static async Task RetryInChildProcess(string directory, CancellationToken cancellationToken)
    {
        var type = typeof(FailureStoreProcessTests);
        var start = new ProcessStartInfo("dotnet")
        {
            ArgumentList =
            {
                type.Assembly.Location,
                "-method", $"{type.FullName}.{nameof(Check_ShouldReplayAndShrinkAFailureFromAnotherProcess)}"
            },
            Environment = { [ChildDirectory] = directory },
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        try
        {
            await process.WaitForExitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) when (process.HasExited)
            {
            }

            await process.WaitForExitAsync(CancellationToken.None);
            await Task.WhenAll(output, error);
            throw;
        }

        Assert.True(process.ExitCode == 0, await output + await error);
    }
}
