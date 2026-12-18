namespace SchoolMS.Application.Abstractions;

/// <summary>A worksheet to write. ColumnLists adds dropdown validation for a column (by index).</summary>
public sealed record ExcelSheet(
    string Name,
    IReadOnlyList<string> Headers,
    IEnumerable<IReadOnlyList<object?>> Rows,
    IReadOnlyDictionary<int, IReadOnlyList<string>>? ColumnLists = null,
    string? Title = null);

/// <summary>Excel import/export (ClosedXML in Infrastructure).</summary>
public interface IExcelService
{
    byte[] Write(params ExcelSheet[] sheets);

    /// <summary>
    /// Reads the first worksheet. The first non-empty row is the header. Returns one dictionary per data row
    /// (header → text, case-insensitive), plus the Excel row number. Date cells are returned as yyyy-MM-dd.
    /// </summary>
    IReadOnlyList<(int RowNumber, IReadOnlyDictionary<string, string?> Values)> ReadFirstSheet(Stream content);
}
