using System;
using System.Linq;
using Microsoft.Extensions.Logging;
using Moq;
using Xunit;

namespace CrawlerService.Application.Tests.Runner;

internal static class LoggerMockExtensions
{
    //verifies the number of log entries of the given level whose formatted message contains the given text
    public static void VerifyLogged(this Mock<ILogger> logger, LogLevel logLevel, string messagePart, Times times)
    {
        int count = logger.Invocations.Count(invocation =>
            invocation.Method.Name == nameof(ILogger.Log) && invocation.Arguments[0] is LogLevel level &&
            level == logLevel &&
            (invocation.Arguments[2]?.ToString() ?? string.Empty).Contains(messagePart, StringComparison.Ordinal));
        Assert.True(times.Validate(count),
            $"Expected {times} log entries of level {logLevel} containing \"{messagePart}\", but found {count}.");
    }
}
