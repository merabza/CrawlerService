using System;
using System.Collections.Generic;
using System.Threading;
using CrawlerService.Application.RobotsTxt;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlModels;

namespace CrawlerService.Application.Crawling;

public sealed class ProcData // : IDisposable
{
    private const int MaxCacheRecordCount = 10000;
    //ბაზის collation რეგისტრს არ არჩევს: ".PDF" და ".pdf" ერთი გაფართოებაა
    private readonly Dictionary<string, ExtensionModel> _extensionsCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, HostModel> _hostsCache = new();

    //გასაღები: ფსევდოფოლდერის სრული მისამართი (scheme://host/path/)
    private readonly Dictionary<string, PseudoFolder> _pseudoFoldersCache = new();

    //private readonly ConcurrentDictionary<int, List<UrlAllowModel>> _urlAllowsCache = new();
    private readonly Dictionary<int, Robots?> _robots = new();
    private readonly Dictionary<string, SchemeModel> _schemesCache = new();
    private readonly Lock _stateIdLock = new();
    private readonly Dictionary<string, Term> _termCache = new();
    private readonly Dictionary<string, TermType> _termTypesCache = new();
    //გასაღები: ბმულის სრული სახელი. ჰეშ-კოდი გასაღებად არ ვარგა: ერთნაირი ჰეშ-კოდის მქონე ორი ბმული
    //ერთმანეთს ჩაანაცვლებდა, შენახვამდე კი ქეშში დაკარგული ბმული ბაზაშიც არ ჩანს
    private readonly Dictionary<string, UrlModel> _urlCache = new();

    //private readonly Queue<UrlModel> _urlsQueue = new();

    private int _lastStateId;

    public UrlModel? GetUrlByName(string urName)
    {
        return _urlCache.GetValueOrDefault(urName);
    }

    public bool NeedsToReduceCache()
    {
        return _urlCache.Count > MaxCacheRecordCount || _termCache.Count > MaxCacheRecordCount ||
               _pseudoFoldersCache.Count > MaxCacheRecordCount;
    }

    public void ReduceCache()
    {
        if (_urlCache.Count > MaxCacheRecordCount)
        {
            _urlCache.Clear();
        }

        if (_schemesCache.Count > MaxCacheRecordCount)
        {
            _schemesCache.Clear();
        }

        if (_extensionsCache.Count > MaxCacheRecordCount)
        {
            _extensionsCache.Clear();
        }

        if (_hostsCache.Count > MaxCacheRecordCount)
        {
            _hostsCache.Clear();
        }

        if (_termTypesCache.Count > MaxCacheRecordCount)
        {
            _termTypesCache.Clear();
        }

        if (_termCache.Count > MaxCacheRecordCount)
        {
            _termCache.Clear();
        }

        if (_pseudoFoldersCache.Count > MaxCacheRecordCount)
        {
            _pseudoFoldersCache.Clear();
        }
    }

    //public void ClearUrlAllows(int hostId)
    //{
    //    if (_urlAllowsCache.ContainsKey(hostId))
    //        _urlAllowsCache.Remove(hostId, out _);
    //}

    //public void AddUrlAllow(int hostId, UrlAllowModel urlAllowModel)
    //{
    //    if ( !_urlAllowsCache.ContainsKey(hostId))
    //        _urlAllowsCache.AddOrUpdate(hostId, [], (_, _) => []);
    //    _urlAllowsCache[hostId].Add(urlAllowModel);
    //}

    //public bool IsUrlValidByRobotsRules(UrlData urlData, ICrawlerRepository repository)
    //{
    //    var hostId = urlData.Host.HostId;
    //    Robots? robots;
    //    if (!_robots.ContainsKey(hostId))
    //    {//შევეცადოთ ჩავტვირთოთ ბაზიდან, თუ რა თქმა უნდა გადანახული არის
    //        robots = repository.LoadRobotsFromBase(hostId);
    //        if (robots is null)
    //            robots = LoadRobotsFromSite(hostId);
    //        if (robots is not null)
    //            repository.SaveRobotsToBase(hostId, robots);
    //        SetRobotsCache(hostId, robots);
    //    }

    //    robots = _robots[hostId];
    //    return robots is null || robots.IsPathAllowed("*", urlData.CheckedUri);
    //}

    public Robots? GetRobots(int hostId)
    {
        return _robots.GetValueOrDefault(hostId);
    }

    public void AddUrl(UrlModel url)
    {
        if (!_urlCache.TryAdd(url.UrlName, url))
        {
            _urlCache[url.UrlName] = url;
        }
    }

    internal int GetNewStateId()
    {
        lock (_stateIdLock)
        {
            _lastStateId++;
            return _lastStateId;
        }
    }

    public SchemeModel? GetSchemeByName(string schemeName)
    {
        return _schemesCache.GetValueOrDefault(schemeName);
    }

    public void AddScheme(SchemeModel scheme)
    {
        _schemesCache.TryAdd(scheme.SchName, scheme);
    }

    public ExtensionModel? GetExtensionByName(string extensionName)
    {
        return _extensionsCache.GetValueOrDefault(extensionName);
    }

    public void AddExtension(ExtensionModel extension)
    {
        _extensionsCache.TryAdd(extension.ExtName, extension);
    }

    public HostModel? GetHostByName(string hostName)
    {
        return _hostsCache.GetValueOrDefault(hostName);
    }

    public void AddHost(HostModel host)
    {
        _hostsCache.TryAdd(host.HostName, host);
    }

    public PseudoFolder? GetPseudoFolderByAddress(string folderAddress)
    {
        return _pseudoFoldersCache.GetValueOrDefault(folderAddress);
    }

    public void AddPseudoFolder(string folderAddress, PseudoFolder pseudoFolder)
    {
        _pseudoFoldersCache.TryAdd(folderAddress, pseudoFolder);
    }

    internal TermType? GetTermTypeByKey(string termTypeName)
    {
        return _termTypesCache.GetValueOrDefault(termTypeName);
    }

    public void AddTermType(TermType termTypeInBase)
    {
        _termTypesCache.TryAdd(termTypeInBase.TtKey, termTypeInBase);
    }

    public Term? GetTermByName(string termText)
    {
        return _termCache.GetValueOrDefault(termText);
    }

    public void AddTerm(Term term)
    {
        _termCache.TryAdd(term.TermText, term);
    }

    //null ნიშნავს, რომ ჰოსტს robots.txt არ აქვს ან ვერ მოიქაჩა
    public void SetRobotsCache(int hostId, Robots? robots)
    {
        if (!_robots.TryAdd(hostId, robots))
        {
            _robots[hostId] = robots;
        }
    }

    public bool IsHostCachedInRobotsDictionary(int hostId)
    {
        return _robots.ContainsKey(hostId);
    }

    //#region Singletone

    //private static ProcData? _instance;
    //private static readonly Lock SyncRoot = new();

    //public static ProcData Instance
    //{
    //    get
    //    {
    //        if (_instance != null)
    //            return _instance;
    //        lock (SyncRoot) //thread safe singleton
    //        {
    //            // ReSharper disable once DisposableConstructor
    //            _instance ??= new ProcData();
    //        }

    //        return _instance;
    //    }
    //}

    //public static void NewSession()
    //{
    //    if (_instance == null) return;
    //    _instance.Dispose();
    //    _instance = null;
    //}

    //#endregion

    //#region IDisposable

    //public void Dispose()
    //{
    //    Dispose(true);
    //    GC.SuppressFinalize(this);
    //}

    ////Every unsealed root IDisposable type must provide its own protected virtual void Dispose(bool) method. 
    ////Dispose() should call Dipose(true) and Finalize should call Dispose(false). 
    ////If you are creating an unsealed root IDisposable type, you must define Dispose(bool) and call it
    //~ProcData()
    //{
    //    // Finalizer calls Dispose(false)
    //    Dispose(false);
    //}

    //private void Dispose(bool disposing)
    //{
    //    if (disposing)
    //    {
    //        // free managed resources
    //    }
    //    // free native resources if there are any.
    //    //if (nativeResource != IntPtr.Zero)
    //    //{
    //    //  Marshal.FreeHGlobal(nativeResource);
    //    //  nativeResource = IntPtr.Zero;
    //    //}
    //}

    //#endregion
}
