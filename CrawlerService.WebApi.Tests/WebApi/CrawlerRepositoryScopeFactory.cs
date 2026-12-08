using System;
using CrawlerService.Application.Repositories;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace CrawlerService.WebApi.Tests.WebApi;

// Scope factory mock: every created scope resolves the given crawler repository
internal sealed class CrawlerRepositoryScopeFactory
{
    public CrawlerRepositoryScopeFactory(ICrawlerRepository repository)
    {
        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider.Setup(p => p.GetService(typeof(ICrawlerRepository))).Returns(repository);
        Scope.SetupGet(s => s.ServiceProvider).Returns(serviceProvider.Object);
        Factory.Setup(f => f.CreateScope()).Returns(Scope.Object);
    }

    public Mock<IServiceScopeFactory> Factory { get; } = new();
    public Mock<IServiceScope> Scope { get; } = new();
}
