using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Versioning;
using QuickCheck.Xunit.Tests.Harness;
using Xunit.Sdk;

namespace QuickCheck.Xunit.Tests;

public sealed class FailureStoreTests
{
    private class Samples
    {
        private static IEnumerable<object?[]> Pins => [[0]];
        private static Generator<int> Positive => Generate.Between(1, 100);

        [MemberExample(nameof(Pins))]
        public bool Only_zero([Generator(nameof(Positive))] int value)
        {
            TestContext.Current.TestOutputHelper!.WriteLine($"Checked {value}");
            return value == 0;
        }

        public void Other(List<int> items) => _ = items;
    }

    private sealed class Inherited : Samples;

    [Fact]
    public async Task Run_AfterSerialization_ShouldCheckMemberExamplesBeforeSavedFailures()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var attribute = new PropertyAttribute { Seed = 1, FailureStoreDirectory = directory.FullName };
            var first = await TestHost.Run(typeof(Samples), nameof(Samples.Only_zero), attribute);
            Assert.Contains("Replay = \"1:0\"", Assert.Single(first.OfType<ITestFailed>()).Messages[0]);

            attribute.Seed = 2;
            var discovered = await TestHost.Discover(typeof(Samples), nameof(Samples.Only_zero), attribute);
            var serializer = SerializationHelper.Instance;
            var testCase = Assert.IsType<PropertyTestCase>(serializer.Deserialize(serializer.Serialize(discovered)));
            var messages = await TestHost.Run(testCase);

            var failed = Assert.Single(messages.OfType<ITestFailed>());
            Assert.StartsWith("Checked 0" + Environment.NewLine, failed.Output);
            Assert.Contains("saved example", failed.Messages[0]);
            Assert.Contains("Replay = \"1:0\"", failed.Messages[0]);
            Assert.Contains("temporarily remove any [Example] and [MemberExample]", failed.Messages[0]);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    [Fact]
    public async Task Discover_WithStore_ShouldKeyInheritedPropertiesByConcreteTestClassAndSignature()
    {
        var attribute = new PropertyAttribute { FailureStoreDirectory = ".quickcheck" };
        var original = Assert.IsType<PropertyTestCase>(
            await TestHost.Discover(typeof(Samples), nameof(Samples.Other), attribute));
        var inherited = Assert.IsType<PropertyTestCase>(
            await TestHost.Discover(typeof(Inherited), nameof(Samples.Other), attribute));

        var store = Assert.IsType<FailureStore>(original.Options.FailureStore);
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, ".quickcheck"), store.DirectoryPath);
        Assert.Equal($"QuickCheck.Xunit.v3.Tests:{AppContext.TargetFrameworkName}:"
            + "QuickCheck.Xunit.Tests.FailureStoreTests+Samples.Other(System.Collections.Generic.List`1[System.Int32])",
            store.PropertyId);
        Assert.NotEqual(store.PropertyId, Assert.IsType<FailureStore>(inherited.Options.FailureStore).PropertyId);
    }

    [Fact]
    public async Task Discover_WithSharedStore_ShouldDistinguishTargetPlatformsAndVersions()
    {
        var neutral = await DiscoverId(null);
        var windows = await DiscoverId("Windows7.0");
        var newerWindows = await DiscoverId("Windows10.0");

        Assert.Distinct([neutral, windows, newerWindows]);

        static async Task<string> DiscoverId(string? platform)
        {
            var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Properties"), AssemblyBuilderAccess.RunAndCollect);
            assembly.SetCustomAttribute(new CustomAttributeBuilder(
                typeof(TargetFrameworkAttribute).GetConstructor([typeof(string)])!, [AppContext.TargetFrameworkName!]));
            if (platform is not null)
            {
                assembly.SetCustomAttribute(new CustomAttributeBuilder(
                    typeof(TargetPlatformAttribute).GetConstructor([typeof(string)])!, [platform]));
            }

            var type = assembly.DefineDynamicModule("Properties").DefineType("Fixture", TypeAttributes.Public);
            var method = type.DefineMethod("Check", MethodAttributes.Public | MethodAttributes.Static, typeof(void), [typeof(int)]);
            method.GetILGenerator().Emit(OpCodes.Ret);

            var attribute = new PropertyAttribute { FailureStoreDirectory = ".quickcheck" };
            var testCase = Assert.IsType<PropertyTestCase>(await TestHost.Discover(type.CreateType(), "Check", attribute));
            return Assert.IsType<FailureStore>(testCase.Options.FailureStore).PropertyId;
        }
    }

    [Fact]
    public async Task Discover_WithBlankStoreDirectory_ShouldReportItOnTheProperty()
    {
        var attribute = new PropertyAttribute { FailureStoreDirectory = " " };
        var testCase = Assert.IsType<PropertyTestCase>(
            await TestHost.Discover(typeof(Samples), nameof(Samples.Other), attribute));

        Assert.Contains("FailureStoreDirectory", testCase.Error);
    }
}
