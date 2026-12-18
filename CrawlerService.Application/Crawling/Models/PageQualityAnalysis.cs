using System;
using System.Collections.Generic;
using System.Linq;

namespace CrawlerService.Application.Crawling.Models;

//გვერდის ანალიზის შედეგი: სიტყვების საერთო რაოდენობა, ბმულების სიტყვები და შინაარსის ბლოკები.
//მეტრიკები ბლოკებიდან ითვლება მას შემდეგ, რაც ცნობილი გახდება, რომელი ბლოკები მეორდება საიტზე
public sealed record PageQualityAnalysis(
    int TotalWordsCount,
    int LinkWordsCount,
    IReadOnlyList<ContentBlock> ContentBlocks)
{
    //საიტზე განმეორებული (შაბლონის) ბლოკები შინაარსში არ ითვლება
    public PageQualityMetrics ToMetrics(IReadOnlySet<long> repeatedBlockHashes)
    {
        List<ContentBlock> contentBlocks = [.. ContentBlocks.Where(b => !repeatedBlockHashes.Contains(b.Hash))];
        HashSet<string> uniqueWords = new(contentBlocks.SelectMany(b => b.UpperAlphabetWords), StringComparer.Ordinal);

        return new PageQualityMetrics(TotalWordsCount, LinkWordsCount,
            contentBlocks.Sum(b => b.UpperAlphabetWords.Count), uniqueWords.Count,
            contentBlocks.Sum(b => b.SentencesCount));
    }
}
