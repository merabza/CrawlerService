using System.Collections.Generic;

namespace CrawlerService.Application.Crawling.Models;

//გვერდის ერთი შინაარსის ბლოკი: მისი ტექსტის ჰეში (საიტზე განმეორებული ბლოკების საპოვნელად),
//ქართული სიტყვები დიდი ასოებით და წინადადებების რაოდენობა
public sealed record ContentBlock(long Hash, IReadOnlyList<string> UpperAlphabetWords, int SentencesCount);
