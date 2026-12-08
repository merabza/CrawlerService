using System;
using Microsoft.Extensions.Logging;
using Moq;

namespace CrawlerService.Application.Tests.Actions;

//CA1873 is a false positive here: the ILogger.Log calls below are Moq expression trees, they are never executed
#pragma warning disable CA1873
internal static class LoggerMockExtensions
{
    //message is the formatted log message (template with substituted arguments)
    public static void VerifyLog(this Mock<ILogger> logger, LogLevel logLevel, string message, Times times)
    {
        logger.Verify(
            l => l.Log(logLevel, It.IsAny<EventId>(),
                It.Is<It.IsAnyType>((state, _) => state != null && state.ToString() == message),
                It.IsAny<Exception?>(), It.IsAny<Func<It.IsAnyType, Exception?, string>>()), times);
    }

    public static void VerifyNoErrorLogged(this Mock<ILogger> logger)
    {
        logger.Verify(
            l => l.Log(LogLevel.Error, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    public static void VerifyNoInformationLogged(this Mock<ILogger> logger)
    {
        logger.Verify(
            l => l.Log(LogLevel.Information, It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }

    //ToolAction.Run catches every exception and logs it, so a logged exception means the action failed unexpectedly
    public static void VerifyNoExceptionLogged(this Mock<ILogger> logger)
    {
        logger.Verify(
            l => l.Log(It.IsAny<LogLevel>(), It.IsAny<EventId>(), It.IsAny<It.IsAnyType>(), It.IsNotNull<Exception>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Never);
    }
}
#pragma warning restore CA1873
