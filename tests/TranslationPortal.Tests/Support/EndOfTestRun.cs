using System.Reflection;
using Xunit.Abstractions;
using Xunit.Sdk;

[assembly: TestFramework("TranslationPortal.Tests.Support.EndOfTestRun", "TranslationPortal.Tests")]

namespace TranslationPortal.Tests.Support;

/// <summary>
/// xUnit's own test framework, with one addition: once every check has run, what outlived single checks is ended (the
/// shared headless browsers and their folders), then this run's own scratch folder is deleted. xUnit 2 offers no other place after the last check and before the run
/// is reported, and the test host is killed a moment after that, too soon for a process-exit handler to finish. A
/// failure here is reported as the run's.
/// </summary>
public sealed class EndOfTestRun(IMessageSink messageSink) : XunitTestFramework(messageSink)
{
    protected override ITestFrameworkExecutor CreateExecutor(AssemblyName assemblyName) =>
        new Executor(assemblyName, SourceInformationProvider, DiagnosticMessageSink);

    private sealed class Executor(AssemblyName assemblyName, ISourceInformationProvider sourceInformationProvider, IMessageSink diagnosticMessageSink)
        : XunitTestFrameworkExecutor(assemblyName, sourceInformationProvider, diagnosticMessageSink)
    {
        protected override async void RunTestCases(
            IEnumerable<IXunitTestCase> testCases, IMessageSink executionMessageSink, ITestFrameworkExecutionOptions executionOptions)
        {
            using var runner = new Runner(TestAssembly, testCases, DiagnosticMessageSink, executionMessageSink, executionOptions);
            await runner.RunAsync();
        }
    }

    private sealed class Runner(
        ITestAssembly testAssembly, IEnumerable<IXunitTestCase> testCases, IMessageSink diagnosticMessageSink, IMessageSink executionMessageSink,
        ITestFrameworkExecutionOptions executionOptions)
        : XunitTestAssemblyRunner(testAssembly, testCases, diagnosticMessageSink, executionMessageSink, executionOptions)
    {
        protected override Task BeforeTestAssemblyFinishedAsync()
        {
            Aggregator.Run(HeadlessEdge.EndEveryBrowser);
            // A browser a failed window check left running writes into this run's folder as it is deleted.
            Aggregator.Run(() =>
            {
                if (ScratchFolder.OwnedRunFolder is { } run)
                {
                    WebView2Teardown.EndBrowsersOver(run);
                }
            });
            Aggregator.Run(ScratchFolder.EndRun);
            return base.BeforeTestAssemblyFinishedAsync();
        }
    }
}
