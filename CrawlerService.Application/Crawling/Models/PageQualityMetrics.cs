namespace CrawlerService.Application.Crawling.Models;

//გვერდის ხარისხის მეტრიკები: რამდენი გამართული ქართული ტექსტია გვერდზე ნავიგაციისა და ბმულების სიების გარეშე
public sealed record PageQualityMetrics(
    int TotalWordsCount,
    int LinkWordsCount,
    int ContentWordsCount,
    int ContentUniqueWordsCount,
    int ContentSentencesCount);
