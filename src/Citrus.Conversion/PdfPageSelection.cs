using Citrus.Core;

namespace Citrus.Conversion;

/// <summary>One-based user ranges, in requested order; blank selects every page. Duplicate pages are rejected.</summary>
public static class PdfPageSelection
{
    public static IReadOnlyList<int> Parse(string? selection, int pageCount)
    {
        if (pageCount < 1) throw new ArgumentOutOfRangeException(nameof(pageCount));
        if (!OperationOptionsValidator.TryParsePageRanges(selection, pageCount, out var ranges))
            throw new ArgumentException("Choose unique one-based pages or ascending ranges within the document, for example 1,3-5.", nameof(selection));
        var pages = new List<int>();
        foreach (var (start, end) in ranges)
            for (int page = start; ; page++)
            {
                pages.Add(page);
                if (page == end) break;
            }
        return pages.ToArray();
    }
}
