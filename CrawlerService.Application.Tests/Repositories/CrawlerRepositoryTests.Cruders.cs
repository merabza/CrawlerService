using System;
using System.Collections.Generic;
using System.Linq;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.TaskModels;
using CrawlerServiceRoot.Domain.TaskStartPoints;
using CrawlerServiceRoot.Domain.UrlModels;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CrawlerService.Application.Tests.Repositories;

public sealed partial class CrawlerRepositoryTests
{
    [Fact]
    public void GetHostsList_StoredHosts_ReturnsAll()
    {
        SeedHost("a.ge");
        SeedHost("b.ge");

        List<HostModel> result = _repository.GetHostsList();

        List<string> expected = ["a.ge", "b.ge"];
        Assert.Equal(expected, result.Select(h => h.HostName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GetHostByName_StoredHost_ReturnsIt()
    {
        SeedHost("a.ge");
        HostModel stored = SeedHost("b.ge");

        HostModel? result = _repository.GetHostByName("b.ge");

        Assert.NotNull(result);
        Assert.Equal(stored.HostId, result.HostId);
    }

    [Fact]
    public void GetHostByName_UnknownHost_ReturnsNull()
    {
        SeedHost("a.ge");

        HostModel? result = _repository.GetHostByName("b.ge");

        Assert.Null(result);
    }

    [Fact]
    public void UpdateHost_DetachedHost_ReturnsItAndPersistsItsChanges()
    {
        HostModel host = SeedHost("a.ge");
        host.HostProhibited = true;

        HostModel result = _repository.UpdateHost(host);
        _repository.SaveChanges();

        Assert.Same(host, result);
        Assert.True(_context.Hosts.AsNoTracking().Single().HostProhibited);
    }

    [Fact]
    public void CreateHost_NewHost_ReturnsItAndPersistsIt()
    {
        HostModel host = new() { HostName = "a.ge" };

        HostModel result = _repository.CreateHost(host);
        _repository.SaveChanges();

        Assert.Same(host, result);
        Assert.Equal("a.ge", Assert.Single(HostNamesInDatabase()));
    }

    [Fact]
    public void DeleteHost_StoredHost_ReturnsItAndRemovesIt()
    {
        HostModel host = SeedHost("a.ge");
        SeedHost("b.ge");

        HostModel result = _repository.DeleteHost(host);
        _repository.SaveChanges();

        Assert.Same(host, result);
        Assert.Equal("b.ge", Assert.Single(HostNamesInDatabase()));
    }

    [Fact]
    public void DeleteUrlGraphNodesByHostId_NodesOfSeveralHosts_DeletesNodesReferencingUrlsOfThatHost()
    {
        SchemeModel scheme = SeedScheme("https");
        ExtensionModel extension = SeedExtension(".html");
        HostModel host = SeedHost("a.ge");
        HostModel otherHost = SeedHost("b.ge");
        HostModel thirdHost = SeedHost("c.ge");
        UrlModel url = SeedUrl("/a", host, extension, scheme, true);
        UrlModel otherHostUrl = SeedUrl("/b", otherHost, extension, scheme, true);
        UrlModel secondOtherHostUrl = SeedUrl("/b2", otherHost, extension, scheme, true);
        UrlModel thirdHostUrl = SeedUrl("/c", thirdHost, extension, scheme, true);
        List<int> keptNodeIds = SeedGraphNodes(url, otherHostUrl, secondOtherHostUrl, thirdHostUrl);

        _repository.DeleteUrlGraphNodesByHostId(host.HostId);

        Assert.Equal(keptNodeIds, UrlGraphNodeIdsInDatabase());
    }

    [Fact]
    public void GetSchemesList_StoredSchemes_ReturnsAll()
    {
        SeedScheme("https");
        SeedScheme("http");

        List<SchemeModel> result = _repository.GetSchemesList();

        List<string> expected = ["http", "https"];
        Assert.Equal(expected, result.Select(s => s.SchName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public void GetSchemeByName_StoredScheme_ReturnsIt()
    {
        SeedScheme("http");
        SchemeModel stored = SeedScheme("https");

        SchemeModel? result = _repository.GetSchemeByName("https");

        Assert.NotNull(result);
        Assert.Equal(stored.SchId, result.SchId);
    }

    [Fact]
    public void GetSchemeByName_UnknownScheme_ReturnsNull()
    {
        SeedScheme("http");

        SchemeModel? result = _repository.GetSchemeByName("https");

        Assert.Null(result);
    }

    [Fact]
    public void UpdateScheme_DetachedScheme_ReturnsItAndPersistsItsChanges()
    {
        SchemeModel scheme = SeedScheme("ftp");
        scheme.SchProhibited = true;

        SchemeModel result = _repository.UpdateScheme(scheme);
        _repository.SaveChanges();

        Assert.Same(scheme, result);
        Assert.True(_context.Schemes.AsNoTracking().Single().SchProhibited);
    }

    [Fact]
    public void CreateScheme_NewScheme_ReturnsItAndPersistsIt()
    {
        SchemeModel scheme = new() { SchName = "https" };

        SchemeModel result = _repository.CreateScheme(scheme);
        _repository.SaveChanges();

        Assert.Same(scheme, result);
        Assert.Equal("https", Assert.Single(_context.Schemes.AsNoTracking()).SchName);
    }

    [Fact]
    public void DeleteScheme_StoredScheme_ReturnsItAndRemovesIt()
    {
        SchemeModel scheme = SeedScheme("ftp");
        SeedScheme("https");

        SchemeModel result = _repository.DeleteScheme(scheme);
        _repository.SaveChanges();

        Assert.Same(scheme, result);
        Assert.Equal("https", Assert.Single(_context.Schemes.AsNoTracking()).SchName);
    }

    [Fact]
    public void DeleteUrlGraphNodesBySchemeId_NodesOfSeveralSchemes_DeletesNodesReferencingUrlsOfThatScheme()
    {
        HostModel host = SeedHost("a.ge");
        ExtensionModel extension = SeedExtension(".html");
        SchemeModel scheme = SeedScheme("https");
        SchemeModel otherScheme = SeedScheme("http");
        SchemeModel thirdScheme = SeedScheme("ftp");
        UrlModel url = SeedUrl("/a", host, extension, scheme, true);
        UrlModel otherSchemeUrl = SeedUrl("/b", host, extension, otherScheme, true);
        UrlModel secondOtherSchemeUrl = SeedUrl("/b2", host, extension, otherScheme, true);
        UrlModel thirdSchemeUrl = SeedUrl("/c", host, extension, thirdScheme, true);
        List<int> keptNodeIds = SeedGraphNodes(url, otherSchemeUrl, secondOtherSchemeUrl, thirdSchemeUrl);

        _repository.DeleteUrlGraphNodesBySchemeId(scheme.SchId);

        Assert.Equal(keptNodeIds, UrlGraphNodeIdsInDatabase());
    }

    [Fact]
    public void GetTasksList_StoredTasks_ReturnsAllWithStartPoints()
    {
        TaskModel task = SeedTask("first");
        SeedTask("second");
        SeedStartPoint(task, "https://a.ge/");
        SeedStartPoint(task, "https://b.ge/");

        List<TaskModel> result = _repository.GetTasksList();

        Assert.Equal(2, result.Count);
        Assert.Equal(2, result.Single(t => t.TaskName == "first").StartPoints.Count);
        Assert.Empty(result.Single(t => t.TaskName == "second").StartPoints);
    }

    [Fact]
    public void GetTaskByName_StoredTask_ReturnsItWithStartPoints()
    {
        SeedTask("first");
        TaskModel stored = SeedTask("second");
        SeedStartPoint(stored, "https://a.ge/");

        TaskModel? result = _repository.GetTaskByName("second");

        Assert.NotNull(result);
        Assert.Equal(stored.TaskId, result.TaskId);
        Assert.Equal("https://a.ge/", Assert.Single(result.StartPoints).StartPoint);
    }

    [Fact]
    public void GetTaskByName_UnknownTask_ReturnsNull()
    {
        SeedTask("first");

        TaskModel? result = _repository.GetTaskByName("second");

        Assert.Null(result);
    }

    [Fact]
    public void CreateTask_NewTask_ReturnsItAndPersistsIt()
    {
        TaskModel task = new() { TaskName = "first" };

        TaskModel result = _repository.CreateTask(task);
        _repository.SaveChanges();

        Assert.Same(task, result);
        Assert.Equal("first", Assert.Single(_context.Tasks.AsNoTracking()).TaskName);
    }

    [Fact]
    public void UpdateTask_DetachedTask_ReturnsItAndPersistsItsChanges()
    {
        TaskModel stored = SeedTask("first");
        TaskModel renamed = new() { TaskId = stored.TaskId, TaskName = "renamed" };

        TaskModel result = _repository.UpdateTask(renamed);
        _repository.SaveChanges();

        Assert.Same(renamed, result);
        Assert.Equal("renamed", Assert.Single(_context.Tasks.AsNoTracking()).TaskName);
    }

    [Fact]
    public void DeleteTask_StoredTask_ReturnsItAndRemovesIt()
    {
        TaskModel task = SeedTask("first");
        SeedTask("second");

        TaskModel result = _repository.DeleteTask(task);
        _repository.SaveChanges();

        Assert.Same(task, result);
        Assert.Equal("second", Assert.Single(_context.Tasks.AsNoTracking()).TaskName);
    }

    [Fact]
    public void AddStartPoint_NewStartPoint_AddsItToTask()
    {
        TaskModel task = SeedTask("first");

        TaskStartPoint result = _repository.AddStartPoint(task.TaskId, "https://a.ge/");
        _repository.SaveChanges();

        TaskStartPoint stored = _context.TaskStartPoints.AsNoTracking().Single();
        Assert.Equal(result.TspId, stored.TspId);
        Assert.Equal(task.TaskId, stored.TaskId);
        Assert.Equal("https://a.ge/", stored.StartPoint);
    }

    [Fact]
    public void GetStartPoint_StoredStartPoint_ReturnsIt()
    {
        TaskModel task = SeedTask("first");
        SeedPartiallyMatchingStartPoints(task);
        TaskStartPoint stored = SeedStartPoint(task, "https://a.ge/");

        TaskStartPoint? result = _repository.GetStartPoint(task.TaskId, "https://a.ge/");

        Assert.NotNull(result);
        Assert.Equal(stored.TspId, result.TspId);
    }

    [Fact]
    public void GetStartPoint_OnlyPartiallyMatchingStartPoints_ReturnsNull()
    {
        TaskModel task = SeedTask("first");
        SeedPartiallyMatchingStartPoints(task);

        TaskStartPoint? result = _repository.GetStartPoint(task.TaskId, "https://a.ge/");

        Assert.Null(result);
    }

    [Fact]
    public void UpdateStartPoint_DetachedStartPoint_ReturnsItAndPersistsItsChanges()
    {
        TaskModel task = SeedTask("first");
        TaskStartPoint stored = SeedStartPoint(task, "https://a.ge/");
        TaskStartPoint changed = new() { TspId = stored.TspId, TaskId = task.TaskId, StartPoint = "https://b.ge/" };

        TaskStartPoint result = _repository.UpdateStartPoint(changed);
        _repository.SaveChanges();

        Assert.Same(changed, result);
        Assert.Equal("https://b.ge/", Assert.Single(_context.TaskStartPoints.AsNoTracking()).StartPoint);
    }

    [Fact]
    public void DeleteStartPoint_StoredStartPoint_ReturnsItAndRemovesIt()
    {
        TaskModel task = SeedTask("first");
        TaskStartPoint startPoint = SeedStartPoint(task, "https://a.ge/");
        SeedStartPoint(task, "https://b.ge/");

        TaskStartPoint result = _repository.DeleteStartPoint(startPoint);
        _repository.SaveChanges();

        Assert.Same(startPoint, result);
        Assert.Equal("https://b.ge/", Assert.Single(_context.TaskStartPoints.AsNoTracking()).StartPoint);
    }

    //Stores the nodes url->other, other->url, other->third and third->secondOther and returns the ids of the last two,
    //which do not reference the given url
    private List<int> SeedGraphNodes(UrlModel url, UrlModel otherUrl, UrlModel secondOtherUrl, UrlModel thirdUrl)
    {
        BatchPart part = SeedBatchPart(SeedBatch("graph"), FirstCreated, null);
        SeedUrlGraphNode(part, url, otherUrl);
        SeedUrlGraphNode(part, otherUrl, url);
        return [SeedUrlGraphNode(part, otherUrl, thirdUrl).UgnId, SeedUrlGraphNode(part, thirdUrl, secondOtherUrl).UgnId];
    }

    private List<int> UrlGraphNodeIdsInDatabase()
    {
        return [.. _context.UrlGraphNodes.AsNoTracking().OrderBy(n => n.UgnId).Select(n => n.UgnId)];
    }

    private TaskModel SeedTask(string taskName)
    {
        return Seed(new TaskModel { TaskName = taskName });
    }

    private TaskStartPoint SeedStartPoint(TaskModel task, string startPoint)
    {
        return Seed(new TaskStartPoint { TaskId = task.TaskId, StartPoint = startPoint });
    }

    //Every stored start point differs from (task, https://a.ge/) in exactly one value
    private void SeedPartiallyMatchingStartPoints(TaskModel task)
    {
        SeedStartPoint(SeedTask("other"), "https://a.ge/");
        SeedStartPoint(task, "https://b.ge/");
    }
}
