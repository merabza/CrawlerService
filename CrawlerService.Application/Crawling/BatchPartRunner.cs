using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using CrawlerService.Application.Crawling.Models;
using CrawlerService.Application.Crawling.States;
using CrawlerService.Application.Repositories;
using CrawlerService.Application.RobotsTxt;
using CrawlerService.Application.RobotsTxt.Entities;
using CrawlerServiceRoot.Domain.Batches;
using CrawlerServiceRoot.Domain.BatchParts;
using CrawlerServiceRoot.Domain.ContentsAnalysis;
using CrawlerServiceRoot.Domain.ExtensionModels;
using CrawlerServiceRoot.Domain.HostContentBlocks;
using CrawlerServiceRoot.Domain.HostModels;
using CrawlerServiceRoot.Domain.PseudoFolders;
using CrawlerServiceRoot.Domain.SchemeModels;
using CrawlerServiceRoot.Domain.Terms;
using CrawlerServiceRoot.Domain.TermsByUrls;
using CrawlerServiceRoot.Domain.TermTypes;
using CrawlerServiceRoot.Domain.UrlModels;
using CrawlerServiceShared.Contracts;
using Microsoft.Extensions.Logging;
using SystemTools.SystemToolsShared;

namespace CrawlerService.Application.Crawling;

public sealed class BatchPartRunner
{
    public const string CrawlerClient = nameof(CrawlerClient);

    //ბლოკი, რომელიც ჰოსტის ამდენ სხვა გვერდზე მაინც შეგვხვდა, საიტის შაბლონად ითვლება
    internal const int RepeatedBlockMinOtherPages = 3;

    private readonly BatchPart _batchPart;

    //private readonly ConsoleFormatter _consoleFormatter = new();
    private readonly ICrawlerRepository _crawlerRepository;
    private readonly ECrawlMode _crawlMode;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly ILogger _logger;
    private readonly CrawlerParameters _par;

    private readonly ParseOnePageParameters _parseOnePageParameters;
    private readonly ICrawlProgressReporter? _progressReporter;

    private ProcData _procData = new();

    //robots.txt-ები, რომლებიც სიტყვების დათვლის რეჟიმში გვერდის მოქაჩვამდე, რიგს გარეშე დამუშავდა.
    //მიმდინარე პორციაში მეორედ აღარ უნდა დამუშავდეს
    private readonly HashSet<int> _robotsTxtUrlIdsProcessedOutOfTurn = [];

    //გვერდის ანალიზისას ნაპოვნი ბმულების გრაფის კვანძები აქ გროვდება (დუბლიკატების გარეშე)
    //და გვერდის ანალიზის ბოლოს გადაეცემა რეპოზიტორიას
    private readonly UrlGraphDeDuplicator _urlGraphDeDuplicator;

    // ReSharper disable once ConvertToPrimaryConstructor
    public BatchPartRunner(ILogger logger, IHttpClientFactory httpClientFactory, ICrawlerRepository crawlerRepository,
        CrawlerParameters par, ParseOnePageParameters parseOnePageParameters, BatchPart batchPart, ECrawlMode crawlMode,
        ICrawlProgressReporter? progressReporter = null)
    {
        _logger = logger;
        _httpClientFactory = httpClientFactory;
        _par = par;
        _parseOnePageParameters = parseOnePageParameters;
        _batchPart = batchPart;
        _crawlMode = crawlMode;
        _crawlerRepository = crawlerRepository;
        _progressReporter = progressReporter;
        _urlGraphDeDuplicator = new UrlGraphDeDuplicator(crawlerRepository);
    }

    public void InitBachPart(List<string> startPoints, Batch batch)
    {
        //_urlGraphNodes.Clear();
        List<string> hostsByBatches = _crawlerRepository.GetHostStartUrlNamesByBatch(batch);
        foreach (string hostName in hostsByBatches)
        {
            //შევამოწმოთ და თუ არ არსებობს შევქმნათ შემდეგი 2 ჩანაწერი მოსაქაჩი გვერდების სიაში:
            //1. {_hostName}
            //2. {_hostName}robots.txt
            TrySaveUrl(_crawlerRepository, $"{hostName}/", 0, _batchPart.BpId);
            TrySaveUrl(_crawlerRepository, $"{hostName}/robots.txt", 0, _batchPart.BpId);
        }

        foreach (Uri? uri in startPoints.Select(UriFactory.GetUri).Where(x => x is not null))
        {
            TrySaveUrl(_crawlerRepository, uri!.AbsoluteUri, 0, _batchPart.BpId);
        }

        //_urlGraphDeDuplicator.CopyToRepository();

        SaveChangesAndReduceCache(_crawlerRepository);

        //რაც არსებობს ამ პარტიის ფარგლებში ყველა Url დაკოპირდეს ახლად შექმნის ნაწილში.
        //ეს საშუალებას მოგვცემს დავადგინოთ საიტზე რომელიმე გვერდი მოკვდა თუ არა.
    }

    //აბრუნებს true-ს, თუ ნაწილში მოსაქაჩად ერთი ბმული მაინც ჩაიტვირთა
    public async Task<bool> RunBatchPart(CancellationToken token = default)
    {
        bool anyUrlsLoaded = false;

        //ჩაიტვირთოს ულუფა წინასწარ განსაზღვრული მაქსიმალური რაოდენობის მოუქაჩავი მისამართების
        //ეს მისამართები ჩადგეს რიგში და სათითაოდ თითოეულისთვის
        //აქედან უნდა დავიწყოთ პორციების ჩატვირთვის ციკლი
        while (true)
        {
            //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
            if (token.IsCancellationRequested)
            {
                return anyUrlsLoaded;
            }

            _procData = new ProcData();
            _robotsTxtUrlIdsProcessedOutOfTurn.Clear();

            if (_progressReporter is not null)
            {
                await _progressReporter.SetMessage("Loading next part Urls...", token);
            }

            List<UrlModel> loadedUrls = LoadUrls(_crawlerRepository, _batchPart);

            if (loadedUrls.Count == 0)
            {
                return anyUrlsLoaded;
            }

            anyUrlsLoaded = true;

            if (_progressReporter is not null)
            {
                await _progressReporter.SetMessage($"Crawling. Urls count in queue is {loadedUrls.Count}", token);
                await _progressReporter.SetLength(loadedUrls.Count, token);
            }

            //_consoleFormatter.UseCurrentLine();

            int analyzedCount = 0;
            foreach (UrlModel urlModel in loadedUrls)
            {
                //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
                if (token.IsCancellationRequested)
                {
                    return anyUrlsLoaded;
                }

                if (!_robotsTxtUrlIdsProcessedOutOfTurn.Contains(urlModel.UrlId))
                {
                    await ProcessPage(_crawlerRepository, urlModel, _batchPart, token);
                }

                analyzedCount++;

                if (_progressReporter is not null)
                {
                    await _progressReporter.IncreasePosition(token);
                }

                if (!_procData.NeedsToReduceCache() && !_crawlerRepository.NeedSaveChanges())
                {
                    continue;
                }

                SaveChangesAndReduceCache(_crawlerRepository);
                _procData = new ProcData();

                StShared.ConsoleWriteInformationLine(_logger, false,
                    $"Analyzed {analyzedCount} from {loadedUrls.Count} loaded Urls");

                if (_progressReporter is not null)
                {
                    await _progressReporter.SetMessage($"Analyzed {analyzedCount} from {loadedUrls.Count} loaded Urls",
                        token);
                }

                //_consoleFormatter.UseCurrentLine();
            }

            //თუ რომელიმე გვერდის ანალიზი შეცდომით შეწყდა, მისი გრაფის კვანძები დედუპლიკატორში დარჩა. ისინი პორციასთან
            //ერთად უნდა შეინახოს, თორემ კონტექსტის გასუფთავების შემდეგ მოწყვეტილ ბმულებზე მიუთითებდნენ
            _urlGraphDeDuplicator.CopyToRepository();
            SaveChangesAndReduceCache(_crawlerRepository);

            //პორციის ყველა ცვლილება შენახულია: კონტექსტი პორციის ობიექტებს (ბმულები, ანალიზის ჩანაწერები,
            //ტერმინები, გრაფის კვანძები...) წყდება, რომ მეხსიერებაში არ დაგროვდნენ. შემდეგი პორცია საჭირო ობიექტებს
            //ბაზიდან თავიდან ჩატვირთავს (ProcData-ც ციკლის დასაწყისში თავიდან იქმნება)
            _crawlerRepository.ClearChangeTracker();
        }
    }

    private List<UrlModel> LoadUrls(ICrawlerRepository crawlerRepository, BatchPart batchPart)
    {
        StShared.ConsoleWriteInformationLine(_logger, false, "Loading next part Urls...");

        CountStatistics(crawlerRepository);

        var getPagesState = new GetPagesState(_logger, crawlerRepository, _par, batchPart, _crawlMode);
        List<UrlModel> urlsLoaded = getPagesState.GetPages();
        StShared.ConsoleWriteInformationLine(_logger, false,
            $"Loading Urls Finished. Urls count in queue is {urlsLoaded.Count}");
        return urlsLoaded;
    }

    private void CountStatistics(ICrawlerRepository crawlerRepository)
    {
        long urlsCount = crawlerRepository.GetUrlsCount(_batchPart.BpId);

        long loadedUrlsCount = crawlerRepository.GetLoadedUrlsCount(_batchPart.BpId);

        long termsCount = crawlerRepository.GetTermsCount();

        StShared.ConsoleWriteInformationLine(_logger, false,
            $"[{DateTime.Now}] Urls {loadedUrlsCount}-{urlsCount} terms {termsCount}");
    }

    private async Task<GetOnePageContentResult> GetOnePageContent(Uri uri, EContentType contentType,
        CancellationToken token = default)
    {
        try
        {
            // ReSharper disable once using
            HttpClient client = _httpClientFactory.CreateClient(CrawlerClient);
            // ReSharper disable once using
            using HttpResponseMessage response =
                await client.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, token);

            //response.Headers.

            if (response.IsSuccessStatusCode)
            {
                //სიტყვების დათვლის რეჟიმში ქრაულერი ნებისმიერ საიტზე გადადის, ამიტომ არატექსტური შიგთავსი
                //(სურათები, ვიდეო, არქივები...) არ იქაჩება და გვერდი 415 სტატუსით აღინიშნება
                string? mediaType = response.Content.Headers.ContentType?.MediaType;
                if (_crawlMode == ECrawlMode.CountWords && contentType == EContentType.Http &&
                    !IsTextMediaType(mediaType))
                {
                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("Skipped non-text content {MediaType} of {Uri}", mediaType, uri);
                    }

                    return new GetOnePageContentResult
                    {
                        StatusCode = HttpStatusCode.UnsupportedMediaType,
                        LastModified = GetPageLastModified(response)
                    };
                }

                string? text;
                if (contentType == EContentType.SiteMapGzFile)
                {
                    // ReSharper disable once using
                    // ReSharper disable once DisposableConstructor
                    await using Stream stream = await response.Content.ReadAsStreamAsync(token);
                    // ReSharper disable once using
                    // ReSharper disable once DisposableConstructor
                    await using var gzStream = new GZipStream(stream, CompressionMode.Decompress);
                    // ReSharper disable once using
                    // ReSharper disable once DisposableConstructor
                    using var reader = new StreamReader(gzStream);
                    text = await reader.ReadToEndAsync(token);
                }
                else
                {
                    text = await response.Content.ReadAsStringAsync(token);
                }

                return new GetOnePageContentResult
                {
                    StatusCode = response.StatusCode, LastModified = GetPageLastModified(response), Content = text
                };
            }

            if (response.StatusCode is HttpStatusCode.Found or HttpStatusCode.MovedPermanently
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                return new GetOnePageContentResult
                {
                    StatusCode = response.StatusCode,
                    LastModified = GetPageLastModified(response),
                    Location = GetPageLocation(response)
                };
            }

            return new GetOnePageContentResult { StatusCode = response.StatusCode };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error when downloading {Uri}", uri);
        }

        return new GetOnePageContentResult { StatusCode = HttpStatusCode.BadRequest };
    }

    private static bool IsTextMediaType(string? mediaType)
    {
        //თუ სერვერმა ტიპი არ მიუთითა, შიგთავსი ტექსტად ითვლება
        return mediaType is null || mediaType.StartsWith("text/", StringComparison.OrdinalIgnoreCase) ||
               mediaType.Contains("html", StringComparison.OrdinalIgnoreCase) ||
               mediaType.Contains("xml", StringComparison.OrdinalIgnoreCase);
    }

    private static string? GetPageLocation(HttpResponseMessage response)
    {
        return response.Headers.TryGetValues("location", out IEnumerable<string>? values)
            ? values.FirstOrDefault()
            : null;
    }

    private static DateTime? GetPageLastModified(HttpResponseMessage response)
    {
        //Last-Modified შიგთავსის სათაურია: HttpClient მას response.Content.Headers-ში ინახავს და არა response.Headers-ში
        return response.Content.Headers.LastModified?.LocalDateTime;
    }

    private void AnalyzeAsRobotsText(ICrawlerRepository crawlerRepository, string content, int fromUrlPageId,
        int batchPartId, int schemeId, int hostId)
    {
        StShared.ConsoleWriteInformationLine(_logger, false, "Analyze as robots.txt");

        crawlerRepository.SaveRobotsTxtToBase(batchPartId, schemeId, hostId, content);

        Robots? robots = RobotsFactory.AnaliseContentAndCreateRobots(_logger, content);

        if (robots is null)
        {
            return;
        }

        _procData.SetRobotsCache(hostId, robots);

        foreach (Sitemap robotsSitemap in robots.Sitemaps)
        {
            TrySaveUrl(crawlerRepository, robotsSitemap.Url.ToString(), fromUrlPageId, batchPartId, true);
        }

        _urlGraphDeDuplicator.CopyToRepository();

        SaveChangesAndReduceCache(crawlerRepository);
    }

    private void AnalyzeAsSiteMap(ICrawlerRepository crawlerRepository, string content, int urlId, int bpId)
    {
        if (TryParseXml(content, out XElement? element) && element is not null)
        {
            AnalyzeAsSiteMapXml(crawlerRepository, element, urlId, bpId);
        }
        else
        {
            AnalyzeAsSiteMapText(crawlerRepository, content, urlId, bpId);
        }
    }

    private void AnalyzeAsHtml(ICrawlerRepository crawlerRepository, string content, UrlModel url, BatchPart batchPart)
    {
        //var uri = new Uri(url.UrlName);

        //_consoleFormatter.WriteInSameLine("Parsing", uri.ToString());
        var parseOnePageState = new ParseOnePageState(_logger, _parseOnePageParameters, content, url);
        parseOnePageState.Execute();

        if (_logger.IsEnabled(LogLevel.Information))
        {
            _logger.LogInformation("Parsed {Url}: extracted {LinksCount} links, {TermsCount} terms", url.UrlName,
                parseOnePageState.ListOfUris.Count, parseOnePageState.UriTerms.Count);
        }

        //_consoleFormatter.WriteInSameLine("Save URLs", uri.ToString());
        foreach (string childUri in parseOnePageState.ListOfUris)
        {
            TrySaveUrl(crawlerRepository, childUri, url.UrlId, batchPart.BpId);
        }

        //ტექსტი (ტერმინები) მხოლოდ ტექსტების მოქაჩვის რეჟიმში ინახება
        if (_crawlMode == ECrawlMode.CollectTexts)
        {
            int position = 0;

            //_consoleFormatter.WriteInSameLine("Save Terms", uri.ToString());
            foreach (UriTerm uriTerm in parseOnePageState.UriTerms)
            {
                TrySaveTerm(crawlerRepository, uriTerm.TermType, uriTerm.Context, url.UrlId, batchPart.BpId,
                    position++);
            }

            //_consoleFormatter.WriteInSameLine("Clear Tail", uri.ToString());
            ClearTermsTail(crawlerRepository, batchPart.BpId, url.UrlId, position);
        }

        //გვერდის ქართული სიტყვების (ანბანის ასოების შემცველი სიტყვების) რაოდენობა ორივე რეჟიმში ინახება,
        //თუ შიგთავსი html დოკუმენტად გაანალიზდა
        if (parseOnePageState.IsHtmlDocumentParsed)
        {
            SaveWordsCount(crawlerRepository, url,
                parseOnePageState.UriTerms.Count(uriTerm => uriTerm.TermType == ETermType.Word));
        }

        if (parseOnePageState.QualityAnalysis is not null)
        {
            SavePageQualityMetrics(crawlerRepository, url, parseOnePageState.QualityAnalysis);
        }

        _urlGraphDeDuplicator.CopyToRepository();
    }

    private bool TryParseXml(string xml, out XElement? element)
    {
        element = null;
        try
        {
            element = XElement.Parse(xml);
            return true;
        }
        catch (XmlException e)
        {
            StShared.WriteWarningLine(e.Message, true, _logger);
            return false;
        }
        catch (Exception ex)
        {
            StShared.WriteException(ex, true, _logger, false);
            return false;
        }
    }

    private void AnalyzeAsSiteMapXml(ICrawlerRepository crawlerRepository, XElement element, int fromUrlPageId,
        int batchPartId)
    {
        //არსებობს Sitemap და Sitemap Index
        //ფორმატების აღწერა ვნახე მისამართზე
        //https://www.conductor.com/academy/xml-sitemap/

        //Sitemap Index-ის ნიმუშია
        /*
          <?xml version="1.0" encoding="UTF-8"?>
           <sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
            <sitemap>
                <loc>http://www.example.com/sitemap1.xml.gz</loc>
                <lastmod>2004-10-01T18:23:17+00:00</lastmod>
            </sitemap>
            <sitemap>
                <loc>http://www.example.com/sitemap2.xml.gz</loc>
                <lastmod>2005-01-01</lastmod>
            </sitemap>
           </sitemapindex>
        */

        //Sitemap-ის ნიმუშია
        /*
          <?xml version="1.0" encoding="UTF-8"?>
           <urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">
            <url>
                <loc>https://www.contentkingapp.com/</loc>
                <lastmod>2017-06-14T19:55:25+02:00</lastmod>
            </url>
            <url>
                <loc>https://www.contentkingapp.com/blog/</loc>
                <lastmod>2016-06-24T10:23:20+02:00</lastmod>
            </url>
           </urlset>
         */

        //პირველ რიგში უნდა დავადგინოთ Sitemap-ს ვაანალიზებთ თუ Sitemap Index-ს

        switch (element.Name.LocalName)
        {
            //თუ პირველი ტეგი არის sitemapindex, მაშინ საქმე გვაქვს Sitemap Index-თან
            case "sitemapindex":
                AnalyzeSiteMapXml(crawlerRepository, element, fromUrlPageId, batchPartId, true);
                break;
            //თუ პირველი ტეგი არის urlset, მაშინ საქმე გვაქვს Sitemap-თან
            case "urlset":
                AnalyzeSiteMapXml(crawlerRepository, element, fromUrlPageId, batchPartId, false);
                break;
            default:
                StShared.WriteErrorLine("Unknown XML Format", true, _logger, false);
                break;
        }
    }

    private void AnalyzeSiteMapXml(ICrawlerRepository crawlerRepository, XContainer sitemapElement, int fromUrlPageId,
        int batchPartId, bool isIndex)
    {
        StShared.ConsoleWriteInformationLine(_logger, false, $"Analyze as Sitemap {(isIndex ? "Index " : " ")}XML");
        string sitemapNodeLocName = isIndex ? "sitemap" : "url";
        foreach (XNode smiNode in sitemapElement.Nodes())
        {
            var sitemapNode = smiNode as XElement;
            if (sitemapNode?.Name.LocalName != sitemapNodeLocName)
            {
                continue;
            }

            foreach (XNode smNode in sitemapNode.Nodes())
            {
                var locNode = smNode as XElement;
                if (locNode?.Name.LocalName == "loc")
                {
                    TrySaveUrl(crawlerRepository, locNode.Value, fromUrlPageId, batchPartId, isIndex);
                }
            }
        }

        _urlGraphDeDuplicator.CopyToRepository();
    }

    private void AnalyzeAsSiteMapText(ICrawlerRepository crawlerRepository, string content, int fromUrlPageId,
        int batchPartId)
    {
        StShared.ConsoleWriteInformationLine(_logger, false, "Analyze as Sitemap Text");

        string[] lines = content.Split('\n');

        foreach (string line in lines)
        {
            TrySaveUrl(crawlerRepository, line, fromUrlPageId, batchPartId);
        }

        _urlGraphDeDuplicator.CopyToRepository();
    }

    internal void TrySaveTerm(ICrawlerRepository crawlerRepository, ETermType termType, string? termContext,
        int termUrlId, int termBatchPartId, int position)
    {
        try
        {
            TermType termTypeInBase = TrySaveTermType(crawlerRepository, termType);

            string? termText = termType switch
            {
                ETermType.ParagraphStart => "<p>",
                ETermType.ParagraphFinish => "</p>",
                ETermType.StatementStart => "<s>",
                ETermType.StatementFinish => "</s>",
                ETermType.ForeignWord => termContext,
                ETermType.Word => termContext,
                ETermType.Punctuation => termContext,
                _ => throw new ArgumentOutOfRangeException(nameof(termType), termType, null)
            };

            if (string.IsNullOrWhiteSpace(termText))
            {
                StShared.WriteErrorLine("termText is empty", true, _logger, false);
                return;
            }

            Term? term = _procData.GetTermByName(termText);
            if (term == null && termTypeInBase.TtId != 0)
            {
                term = crawlerRepository.GetTerm(termText);
            }

            if (term == null)
            {
                term = crawlerRepository.AddTerm(termText, termTypeInBase);
                crawlerRepository.AddTermByUrl(termBatchPartId, termUrlId, term, position);
                _procData.AddTerm(term);
            }
            else
            {
                TermByUrl? termByUrl = crawlerRepository.GeTermByUrlEntry(termBatchPartId, termUrlId, position);

                if (termByUrl == null)
                {
                    crawlerRepository.AddTermByUrl(termBatchPartId, termUrlId, term, position);
                }
                else
                {
                    crawlerRepository.EditTermByUrl(termByUrl, term);
                }
            }
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error occurred executing {MethodName} for {TermContext}", nameof(TrySaveTerm),
                termContext);
            throw new Exception($"Error occurred executing {nameof(TrySaveTerm)} for {termContext}", e);
        }
    }

    private void ClearTermsTail(ICrawlerRepository crawlerRepository, int batchPartId, int urlId, int position)
    {
        crawlerRepository.ClearTermsTail(batchPartId, urlId, position);
    }

    //გვერდზე დათვლილი სიტყვები ინახება ბმულზე და ემატება იმ ფსევდოფოლდერების რეიტინგს, რომლებშიც ბმული დევს
    //(საიტის ძირის ჩათვლით). უკვე დათვლილი გვერდის ხელახალი ანალიზისას მხოლოდ სხვაობა ემატება
    private void SaveWordsCount(ICrawlerRepository crawlerRepository, UrlModel url, int wordsCount)
    {
        List<PseudoFolder> pseudoFolders = GetUrlPseudoFolders(crawlerRepository, url);

        long wordsDelta = wordsCount - (url.WordsCount ?? 0);
        int pagesDelta = url.WordsCount is null ? 1 : 0;
        url.WordsCount = wordsCount;

        foreach (PseudoFolder pseudoFolder in pseudoFolders)
        {
            pseudoFolder.WordsCount += wordsDelta;
            pseudoFolder.PagesCount += pagesDelta;
        }
    }

    //შინაარსის ბლოკი, რომელიც ჰოსტის სხვა RepeatedBlockMinOtherPages გვერდზე მაინც შეგვხვდა, საიტის შაბლონის
    //ნაწილია და გვერდის შინაარსში არ ითვლება. გვერდი ბლოკების მთვლელებს მხოლოდ პირველი ანალიზისას ემატება,
    //რომ ერთი და იმავე გვერდის ხელახალმა ანალიზმა მისი ბლოკები განმეორებულად არ აქციოს
    private static void SavePageQualityMetrics(ICrawlerRepository crawlerRepository, UrlModel url,
        PageQualityAnalysis analysis)
    {
        HashSet<long> repeatedBlockHashes = [];
        List<long> blockHashes = [.. analysis.ContentBlocks.Select(b => b.Hash).Distinct()];
        if (url.HostId != 0 && blockHashes.Count > 0)
        {
            bool isFirstAnalysis = url.TotalWordsCount is null;
            foreach (HostContentBlock block in crawlerRepository.GetOrAddHostContentBlocks(url.HostId, blockHashes))
            {
                //ხელახალი ანალიზისას მთვლელში ეს გვერდიც ზის
                int otherPagesCount = isFirstAnalysis ? block.PagesCount : block.PagesCount - 1;
                if (otherPagesCount >= RepeatedBlockMinOtherPages)
                {
                    repeatedBlockHashes.Add(block.BlockHash);
                }

                if (isFirstAnalysis)
                {
                    block.PagesCount++;
                }
            }
        }

        PageQualityMetrics metrics = analysis.ToMetrics(repeatedBlockHashes);
        url.TotalWordsCount = metrics.TotalWordsCount;
        url.LinkWordsCount = metrics.LinkWordsCount;
        url.ContentWordsCount = metrics.ContentWordsCount;
        url.ContentUniqueWordsCount = metrics.ContentUniqueWordsCount;
        url.ContentSentencesCount = metrics.ContentSentencesCount;
    }

    private List<PseudoFolder> GetUrlPseudoFolders(ICrawlerRepository crawlerRepository, UrlModel url)
    {
        Uri? uri = UriFactory.GetUri(url.UrlName);
        if (uri is null)
        {
            return [];
        }

        HostModel hostModel = TrySaveHostName(crawlerRepository, GetHostName(uri));
        SchemeModel schemeModel = TrySaveScheme(crawlerRepository, GetSchemeName(uri));
        List<PseudoFolder> pseudoFolders = TrySavePseudoFolders(crawlerRepository, schemeModel, hostModel, url.UrlName);

        //ფსევდოფოლდერების დანერგვამდე შენახულ ბმულს ფოლდერი ანალიზისას ებმება
        if (url.PseudoFolderId is null && url.PseudoFolderNavigation is null && pseudoFolders.Count > 0)
        {
            url.PseudoFolderNavigation = pseudoFolders[^1];
        }

        return pseudoFolders;
    }

    //აბრუნებს (და საჭიროების შემთხვევაში ქმნის) იმ ფსევდოფოლდერებს, რომლებშიც ბმული დევს, ძირიდან ყველაზე ღრმამდე.
    //ფოლდერი მხოლოდ ინახება და არ იქაჩება
    private List<PseudoFolder> TrySavePseudoFolders(ICrawlerRepository crawlerRepository, SchemeModel scheme,
        HostModel host, string urlName)
    {
        List<PseudoFolder> pseudoFolders = [];
        PseudoFolder? parentPseudoFolder = null;
        foreach (string folderPath in PseudoFolderHelper.GetContainingFolderPaths(urlName))
        {
            string folderAddress = $"{scheme.SchName}://{host.HostName}{folderPath}";
            PseudoFolder? pseudoFolder = _procData.GetPseudoFolderByAddress(folderAddress);
            if (pseudoFolder is null)
            {
                int folderHashCode = folderAddress.GetDeterministicHashCode();
                if (host.HostId != 0 && scheme.SchId != 0)
                {
                    pseudoFolder = crawlerRepository.GetPseudoFolder(host.HostId, scheme.SchId, folderHashCode,
                        folderPath);
                }

                pseudoFolder ??= crawlerRepository.AddPseudoFolder(folderPath, folderHashCode, host, scheme,
                    parentPseudoFolder);
                _procData.AddPseudoFolder(folderAddress, pseudoFolder);
            }

            pseudoFolders.Add(pseudoFolder);
            parentPseudoFolder = pseudoFolder;
        }

        return pseudoFolders;
    }

    private TermType TrySaveTermType(ICrawlerRepository crawlerRepository, ETermType termType)
    {
        string termTypeName = termType.ToString();
        TermType? termTypeInBase = _procData.GetTermTypeByKey(termTypeName);

        if (termTypeInBase != null)
        {
            return termTypeInBase;
        }

        termTypeInBase = crawlerRepository.CheckAddTermType(termTypeName);

        _procData.AddTermType(termTypeInBase);

        return termTypeInBase;
    }

    public UrlModel? TrySaveUrl(ICrawlerRepository crawlerRepository, string urName, int fromUrlPageId, int batchPartId,
        bool isSiteMap = false, bool isRobotsTxt = false)
    {
        try
        {
            UrlData? urlData = GetUrlData(crawlerRepository, urName);
            if (urlData == null)
            {
                return null;
            }

            if (urlData.Url is null)
            {
                //დადგინდეს Url შეესაბამება თუ არა robots.txt-ში მოცემულ წესებს
                //გვერდზე ნაპოვნი ბმული არ მოიქაჩება, თუ ის კორპუსისთვის უსარგებლო ნიმუშს შეესაბამება.
                //საწყისი წერტილები (fromUrlPageId == 0), robots.txt და საიტმეპები ამ შემოწმებას არ გადიან
                bool isUselessByPattern = fromUrlPageId != 0 && !isSiteMap && !isRobotsTxt &&
                                          UrlPatternFilter.IsBlocked(urlData.CheckedUrName);
                bool isAllowed = isRobotsTxt ||
                                 !isUselessByPattern && IsUrlValidByRobotsRules(crawlerRepository, urlData);

                //ბმული ებმება იმ ფსევდოფოლდერს, რომელშიც დევს (ფოლდერები საჭიროებისამებრ იქმნება)
                List<PseudoFolder> pseudoFolders = TrySavePseudoFolders(crawlerRepository, urlData.Scheme,
                    urlData.Host, urlData.CheckedUrName);

                //ახალი url-ის დამატება
                urlData.Url = crawlerRepository.AddUrl(urlData.CheckedUrName, urlData.UrlHashCode, urlData.Host,
                    urlData.Extension, urlData.Scheme, isSiteMap, isAllowed, pseudoFolders.LastOrDefault());

                _urlGraphDeDuplicator.AddUrlGraph(fromUrlPageId, urlData.Url, batchPartId);

                //აკრძალული ბმულიც ქეშირდება: შენახვამდე ის ბაზაში არ ჩანს და მეორედ ნახვისას ხელახლა დაემატებოდა
                _procData.AddUrl(urlData.Url);
            }
            else
            {
                //url-ი ბაზაში უკვე ყოფილა. გრაფში არის თუ არა, უნდა შემოწმდეს დამატებით
                if (fromUrlPageId == 0 || batchPartId == 0)
                {
                    return urlData.Url;
                }

                //ჯერ შეუნახავი (ამავე ულუფაში აღმოჩენილი) ბმულისთვის ბაზაში კვანძი ვერ იარსებებს,
                //ამიტომ ბაზაში მხოლოდ შენახული ბმულისთვის მოწმდება
                if (urlData.Url.UrlId != 0 &&
                    crawlerRepository.UrlGraphEntryExists(fromUrlPageId, urlData.Url.UrlId, batchPartId))
                {
                    return urlData.Url;
                }

                _urlGraphDeDuplicator.AddUrlGraph(fromUrlPageId, urlData.Url, batchPartId);
            }

            return urlData.Url;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error occurred executing {MethodName} for {Url}", nameof(TrySaveUrl), urName);
            throw new Exception($"Error occurred executing {nameof(TrySaveUrl)} for {urName}", e);
        }
    }

    private bool IsUrlValidByRobotsRules(ICrawlerRepository crawlerRepository, UrlData urlData)
    {
        int hostId = urlData.Host.HostId;
        int schemeId = urlData.Scheme.SchId;

        if (!_batchPart.BatchNavigation.HostsByBatches.Any(x => x.SchemeId == schemeId && x.HostId == hostId))
        {
            return true;
        }

        Robots? robots = _procData.GetRobots(hostId);

        if (robots is not null)
        {
            return robots.IsPathAllowed("*", urlData.AbsolutePath);
        }

        //დადგინდეს hostId-ისთვის ელემენტი არსებობს თუ არა რობოტების დიქშინარეში
        bool isHostCachedInRobotsDictionary = _procData.IsHostCachedInRobotsDictionary(hostId);
        //თუ დაქეშილი არ არის
        if (isHostCachedInRobotsDictionary)
        {
            return true;
        }

        //შევეცადოთ ჩავტვირთოთ ბაზიდან, თუ რა თქმა უნდა გადანახული არის
        robots = RobotsFromBase(crawlerRepository, schemeId, hostId);

        //if (robots is null)
        //    SaveUrlAndProcessOnePage(crawlerRepository,
        //        $"{urlData.Scheme.SchName}://{urlData.Host.HostName}/robots.txt", false, true);

        //robots = RobotsFromBase(crawlerRepository, schemeId, hostId);

        return robots is null || robots.IsPathAllowed("*", urlData.AbsolutePath);
    }

    private async Task SaveUrlAndProcessOnePage(ICrawlerRepository crawlerRepository, string strUrl,
        bool isSiteMap = false, bool isRobotsTxt = false, CancellationToken token = default)
    {
        //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
        if (token.IsCancellationRequested)
        {
            return;
        }

        UrlModel? urlModel = TrySaveUrl(crawlerRepository, strUrl, 0, _batchPart.BpId, isSiteMap, isRobotsTxt);
        if (urlModel is null)
        {
            return;
        }

        SaveChangesAndReduceCache(crawlerRepository);
        await ProcessPage(crawlerRepository, urlModel, _batchPart, token);
        SaveChangesAndReduceCache(crawlerRepository);
    }

    private async Task<bool> IsAllowedByHostRobots(ICrawlerRepository crawlerRepository, UrlModel url, Uri uri,
        CancellationToken token)
    {
        if (uri.LocalPath == "/robots.txt")
        {
            return true;
        }

        if (!_procData.IsHostCachedInRobotsDictionary(url.HostId))
        {
            //ჯერ ბაზაში მოიძებნოს ამ Batch part-ში უკვე მოქაჩული robots.txt, თუ არ არის, ახლავე მოიქაჩოს
            Robots? robots = RobotsFromBase(crawlerRepository, url.SchemeId, url.HostId);
            if (robots is null)
            {
                await LoadHostRobotsTxt(crawlerRepository, uri, token);
            }
            else
            {
                _procData.SetRobotsCache(url.HostId, robots);
            }

            //თუ robots.txt არ არსებობს ან ვერ მოიქაჩა, ჰოსტის ყველა გვერდი დაშვებულია
            if (!_procData.IsHostCachedInRobotsDictionary(url.HostId))
            {
                _procData.SetRobotsCache(url.HostId, null);
            }
        }

        Robots? hostRobots = _procData.GetRobots(url.HostId);
        return hostRobots is null || hostRobots.IsPathAllowed("*", uri.AbsolutePath);
    }

    private async Task LoadHostRobotsTxt(ICrawlerRepository crawlerRepository, Uri uri, CancellationToken token)
    {
        UrlModel? robotsTxtUrl = TrySaveUrl(crawlerRepository, $"{uri.Scheme}://{uri.Authority}/robots.txt", 0,
            _batchPart.BpId, false, true);
        if (robotsTxtUrl is null)
        {
            return;
        }

        //ჯერ შენახვა: ახალ ბმულს ანალიზის ჩანაწერისთვის იდენტიფიკატორი სჭირდება, ხოლო ამ პორციაში უკვე
        //დამუშავებული robots.txt-ის ჯერ შეუნახავი ანალიზის ჩანაწერი მხოლოდ შენახვის შემდეგ ჩანს ბაზაში
        crawlerRepository.SaveChangesWithTransaction();

        //ამ Batch part-ში უკვე ნაცადი robots.txt ხელახლა არ იქაჩება
        if (crawlerRepository.GetContentAnalysis(_batchPart.BpId, robotsTxtUrl.UrlId) is not null)
        {
            return;
        }

        await ProcessPage(crawlerRepository, robotsTxtUrl, _batchPart, token);
        _robotsTxtUrlIdsProcessedOutOfTurn.Add(robotsTxtUrl.UrlId);
    }

    private Robots? RobotsFromBase(ICrawlerRepository crawlerRepository, int schemeId, int hostId)
    {
        string? robotsTxt = crawlerRepository.LoadRobotsFromBase(_batchPart.BpId, schemeId, hostId);
        return robotsTxt is not null ? RobotsFactory.AnaliseContentAndCreateRobots(_logger, robotsTxt) : null;
    }

    private UrlData? GetUrlData(ICrawlerRepository crawlerRepository, string urName)
    {
        Uri? myUri = UriFactory.GetUri(urName);
        if (myUri == null)
        {
            return null;
        }

        string host = GetHostName(myUri);

        string absolutePath = myUri.AbsolutePath;

        string? extension = Path.GetExtension(absolutePath).Truncate(ExtensionModelsConstants.ExtensionNameLength);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = "NoExtension";
        }

        string scheme = GetSchemeName(myUri);

        HostModel hostModel = TrySaveHostName(crawlerRepository, host);
        ExtensionModel extensionModel = TrySaveExtension(crawlerRepository, extension);
        SchemeModel schemeModel = TrySaveScheme(crawlerRepository, scheme);

        Uri? checkedUrlResult = UrlNameHelper.ToCheckedUrlName(urName);
        if (checkedUrlResult is null)
        {
            return null;
        }

        int urlHashCode = checkedUrlResult.AbsoluteUri.GetDeterministicHashCode();

        UrlModel? url = _procData.GetUrlByName(checkedUrlResult.AbsoluteUri);

        if (url is null && hostModel.HostId != 0 && extensionModel.ExtId != 0 && schemeModel.SchId != 0)
        {
            url = crawlerRepository.GetUrl(hostModel.HostId, extensionModel.ExtId, schemeModel.SchId, urlHashCode,
                checkedUrlResult.AbsoluteUri);
        }

        var urlData = new UrlData(hostModel, extensionModel, schemeModel, checkedUrlResult.AbsoluteUri, absolutePath,
            urlHashCode, url);

        return urlData;
    }

    private static string GetHostName(Uri uri)
    {
        string? host = uri.Host.Truncate(HostModelConstants.HostNameLength);
        return string.IsNullOrWhiteSpace(host) ? "InvalidHostName" : host;
    }

    private static string GetSchemeName(Uri uri)
    {
        string? scheme = uri.Scheme.Truncate(SchemeModelsConstants.SchemeNameLength);
        return string.IsNullOrWhiteSpace(scheme) ? "InvalidSchemeName" : scheme;
    }

    private HostModel TrySaveHostName(ICrawlerRepository crawlerRepository, string hostName)
    {
        HostModel? host = _procData.GetHostByName(hostName);

        if (host != null)
        {
            return host;
        }

        host = crawlerRepository.CheckAddHostName(hostName);

        _procData.AddHost(host);

        return host;
    }

    private ExtensionModel TrySaveExtension(ICrawlerRepository crawlerRepository, string extensionName)
    {
        ExtensionModel? extension = _procData.GetExtensionByName(extensionName);

        if (extension != null)
        {
            return extension;
        }

        extension = crawlerRepository.CheckAddExtensionName(extensionName);

        _procData.AddExtension(extension);

        return extension;
    }

    private SchemeModel TrySaveScheme(ICrawlerRepository crawlerRepository, string schemeName)
    {
        SchemeModel? scheme = _procData.GetSchemeByName(schemeName);

        if (scheme != null)
        {
            return scheme;
        }

        scheme = crawlerRepository.CheckAddSchemeName(schemeName);

        _procData.AddScheme(scheme);

        return scheme;
    }

    private void SaveChangesAndReduceCache(ICrawlerRepository crawlerRepository)
    {
        StShared.ConsoleWriteInformationLine(_logger, false, $"[{DateTime.Now}] Save Changes");

        crawlerRepository.SaveChangesWithTransaction();

        StShared.ConsoleWriteInformationLine(_logger, false, $"[{DateTime.Now}] CountStatistics");

        CountStatistics(crawlerRepository);
    }

    private async Task ProcessPage(ICrawlerRepository crawlerRepository, UrlModel urlForProcess, BatchPart batchPart,
        CancellationToken token = default)
    {
        //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
        if (token.IsCancellationRequested)
        {
            return;
        }

        try
        {
            var uri = new Uri(urlForProcess.UrlName);

            //DateTime startedAt = DateTime.Now;

            if (_progressReporter is not null)
            {
                await _progressReporter.SetMessage(CrawlerReCounterConstants.WorkingOn, uri.ToString(), token);
            }

            //სიტყვების დათვლის რეჟიმში ქრაულერი ნებისმიერ საიტზე გადადის, ამიტომ ჰოსტის robots.txt-ის წესები
            //გვერდის მოქაჩვამდე მოწმდება. აკრძალული გვერდი რიგიდან ამოირიცხება
            if (_crawlMode == ECrawlMode.CountWords &&
                !await IsAllowedByHostRobots(crawlerRepository, urlForProcess, uri, token))
            {
                if (_logger.IsEnabled(LogLevel.Information))
                {
                    _logger.LogInformation("Page {Uri} is disallowed by robots.txt", uri);
                }

                urlForProcess.IsAllowed = false;
                return;
            }

            //_consoleFormatter.WriteInSameLine("Downloading", uri.ToString());

            GetOnePageContentResult getOnePageContentResult =
                //მოიქაჩოს მისამართის მიხედვით Gz კონტენტი გახსნით
                urlForProcess.IsSiteMap && string.Equals(urlForProcess.ExtensionNavigation.ExtName, ".gz",
                    StringComparison.OrdinalIgnoreCase)
                    ? await GetOnePageContent(uri, EContentType.SiteMapGzFile, token)
                    :
                    //მოიქაჩოს მისამართის მიხედვით კონტენტი
                    await GetOnePageContent(uri, EContentType.Http, token);

            string? content = getOnePageContentResult.Content;
            HttpStatusCode statusCode = getOnePageContentResult.StatusCode;
            DateTime? lastModifiedDate = getOnePageContentResult.LastModified;
            string? location = getOnePageContentResult.Location;

            if (content is null)
            {
                if (location is not null)
                {
                    //თუ location არასრული მისამართია, მაშინ უნდა დაანგარიშდეს სრული მისამართი
                    //(Uri.TryCreate UriKind.Absolute-ით აქ არ ვარგა: Linux-ზე "/"-ით დაწყებულ location-ს
                    //აბსოლუტურ file:/// მისამართად თვლის)
                    var locationUri = new Uri(uri, location);

                    if (_logger.IsEnabled(LogLevel.Information))
                    {
                        _logger.LogInformation("Page {Uri} is redirected ({StatusCode}) to {Location}", uri,
                            (int)statusCode, locationUri);
                    }

                    TrySaveUrl(crawlerRepository, locationUri.ToString(), urlForProcess.UrlId, batchPart.BpId);
                    _urlGraphDeDuplicator.CopyToRepository();
                    //დავადასტუროთ, რომ ამ გვერდის გაანალიზება ვერ მოხდა.
                    crawlerRepository.CreateContentAnalysisRecord(batchPart.BpId, urlForProcess.UrlId, statusCode,
                        lastModifiedDate);
                    return;
                }

                //დავადასტუროთ, რომ ამ გვერდის გაანალიზება ვერ მოხდა.
                crawlerRepository.CreateContentAnalysisRecord(batchPart.BpId, urlForProcess.UrlId, statusCode,
                    lastModifiedDate);

                _logger.LogWarning("Page not loaded {Uri}: status {StatusCode}", uri, (int)statusCode);

                return;
            }

            if (_logger.IsEnabled(LogLevel.Information))
            {
                _logger.LogInformation("Downloaded {Uri}: status {StatusCode}, content length {ContentLength}", uri,
                    (int)statusCode, content.Length);
            }

            //urlForProcess.LastDownloaded = DateTime.Now;
            //urlForProcess.DownloadTryCount++;
            //_repository.UpdateUrlData(urlForProcess);

            //გაანალიზდეს კონტენტი კონტენტის ტიპის მიხედვით
            //_consoleFormatter.WriteInSameLine("Analyze content of", uri.ToString());

            //robots.txt, sitemap, html
            if (uri.LocalPath == "/robots.txt")
                //გავაანალიზოთ როგორც robots.txt
            {
                AnalyzeAsRobotsText(crawlerRepository, content, urlForProcess.UrlId, batchPart.BpId,
                    urlForProcess.SchemeId, urlForProcess.HostId);
            }
            else if (urlForProcess.IsSiteMap)
                //გავაანალიზოთ როგორც SiteMap
            {
                AnalyzeAsSiteMap(crawlerRepository, content, urlForProcess.UrlId, batchPart.BpId);
            }
            else
                //გავაანალიზოთ როგორც Html
            {
                AnalyzeAsHtml(crawlerRepository, content, urlForProcess, batchPart);
            }

            //გაანალიზების შედეგად ნაპოვნი მისამართები დარეგისტრირდეს ბაზაში TrySaveUrl მეთოდის გამოყენებით

            //გაანალიზების შედეგად ნაპოვნი ქართული სიტყვები დარეგისტრირდეს ბაზაში

            //ასევე უნდა დარეგისტრირდეს სიტყვისა და მისამართის თანაკვეთა (ანუ სადაც ვიპოვეთ ეს სიტყვა)1

            //_consoleFormatter.WriteInSameLine("Copy Graph", uri.ToString());

            _urlGraphDeDuplicator.CopyToRepository();

            //დავადასტუროთ, რომ ამ გვერდის გაანალიზება მოხდა.
            crawlerRepository.CreateContentAnalysisRecord(batchPart.BpId, urlForProcess.UrlId, statusCode,
                lastModifiedDate);

            //_consoleFormatter.WriteInSameLine("Finished",
            //    $"{uri} ({DateTime.Now.MillisecondsDifference(startedAt)}ms)");
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Error when working on {Url}", urlForProcess.UrlName);

            //ანალიზის ჩანაწერის გარეშე ჩავარდნილი გვერდი ყოველ პორციაში თავიდან ჩაიტვირთებოდა და ნაწილი ვერასდროს
            //დაიხურებოდა. შეჩერებისას კი გვერდი შემდეგი გაშვებისთვის რჩება
            if (!token.IsCancellationRequested)
            {
                crawlerRepository.CreateContentAnalysisRecord(batchPart.BpId, urlForProcess.UrlId,
                    HttpStatusCode.UnprocessableContent, null);
            }
        }
    }

    public async ValueTask<bool> DoOnePage(string strUrName, bool deleteContentForReanalyze,
        CancellationToken token = default)
    {
        //თუ მოთხოვნილია პროცესის შეჩერება, გამოვიდეთ მეთოდიდან
        if (token.IsCancellationRequested)
        {
            return false;
        }

        _procData = new ProcData();

        UrlData? urlData = GetUrlData(_crawlerRepository, strUrName);
        if (urlData == null)
        {
            StShared.WriteErrorLine($"Cannot prepare data for uri {strUrName}", true, _logger, false);
            return false;
        }

        ContentAnalysis? contentAnalysis = urlData.Url is not null
            ? _crawlerRepository.GetContentAnalysis(_batchPart.BpId, urlData.Url.UrlId)
            : null;
        if (contentAnalysis != null)
        {
            //გადაწყვეტილება (წაშლა/არ წაშლა) მიღებულია CrawlerConsole-ის მხარეს და გადმოცემულია პარამეტრად
            if (!deleteContentForReanalyze)
            {
                return false;
            }

            _crawlerRepository.DeleteContentAnalysis(contentAnalysis);
        }

        await SaveUrlAndProcessOnePage(_crawlerRepository, urlData.CheckedUrName, token: token);

        return true;
    }
}
