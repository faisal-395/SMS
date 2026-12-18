using System.Globalization;

namespace SchoolMS.Web.Infrastructure;

/// <summary>
/// Builds a link with a query string, leaving out empty values: minimal APIs reject "classId=" for a Guid? parameter.
/// </summary>
public static class QueryUrl
{
    public static string Build(string path, params (string Key, object? Value)[] query)
    {
        var parts = query
            .Select(q => (q.Key, Text: q.Value switch
            {
                null => null,
                DateOnly d => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
                _ => q.Value.ToString(),
            }))
            .Where(q => !string.IsNullOrWhiteSpace(q.Text))
            .Select(q => $"{q.Key}={Uri.EscapeDataString(q.Text!)}")
            .ToList();
        return parts.Count == 0 ? path : $"{path}?{string.Join('&', parts)}";
    }
}
