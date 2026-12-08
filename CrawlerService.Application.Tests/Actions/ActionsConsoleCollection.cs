using Xunit;

namespace CrawlerService.Application.Tests.Actions;

//Tests of this collection redirect the process-wide Console output, so they must not run in parallel with other tests.
//xUnit finds collection definitions only on public types
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ActionsConsoleCollection
{
    public const string Name = "Actions console output";
}
