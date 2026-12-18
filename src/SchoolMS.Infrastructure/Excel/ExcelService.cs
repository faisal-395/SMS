using ClosedXML.Excel;
using SchoolMS.Application.Abstractions;

namespace SchoolMS.Infrastructure.Excel;

public sealed class ExcelService : IExcelService
{
    public byte[] Write(params ExcelSheet[] sheets)
    {
        using var wb = new XLWorkbook();
        IXLWorksheet? lists = null;
        var listColumn = 0;

        foreach (var sheet in sheets)
        {
            var ws = wb.Worksheets.Add(SafeName(sheet.Name));
            var row = 1;
            if (sheet.Title is not null)
            {
                ws.Cell(row, 1).Value = sheet.Title;
                ws.Cell(row, 1).Style.Font.Bold = true;
                ws.Cell(row, 1).Style.Font.FontSize = 14;
                row += 2;
            }

            var headerRow = row;
            for (var c = 0; c < sheet.Headers.Count; c++)
            {
                var cell = ws.Cell(row, c + 1);
                cell.Value = sheet.Headers[c];
                cell.Style.Font.Bold = true;
                cell.Style.Fill.BackgroundColor = XLColor.FromHtml("#DCE6F1");
            }

            foreach (var values in sheet.Rows)
            {
                row++;
                for (var c = 0; c < values.Count; c++) SetValue(ws.Cell(row, c + 1), values[c]);
            }

            if (sheet.ColumnLists is { Count: > 0 })
            {
                lists ??= wb.Worksheets.Add("Lists");
                foreach (var (colIndex, items) in sheet.ColumnLists)
                {
                    if (items.Count == 0) continue;
                    listColumn++;
                    for (var i = 0; i < items.Count; i++) lists.Cell(i + 1, listColumn).Value = items[i];
                    var range = lists.Range(1, listColumn, items.Count, listColumn);
                    ws.Range(headerRow + 1, colIndex + 1, headerRow + 1000, colIndex + 1).CreateDataValidation().List(range, true);
                }
            }

            ws.SheetView.FreezeRows(headerRow);
            ws.Columns().AdjustToContents(headerRow, Math.Min(row, headerRow + 200));
            foreach (var col in ws.ColumnsUsed()) if (col.Width > 60) col.Width = 60;
        }

        if (lists is not null) lists.Visibility = XLWorksheetVisibility.Hidden;
        using var ms = new MemoryStream();
        wb.SaveAs(ms);
        return ms.ToArray();
    }

    public IReadOnlyList<(int RowNumber, IReadOnlyDictionary<string, string?> Values)> ReadFirstSheet(Stream content)
    {
        using var wb = new XLWorkbook(content);
        var ws = wb.Worksheets.First();
        var used = ws.RangeUsed();
        if (used is null) return [];

        var firstRow = used.FirstRow().RowNumber();
        var lastRow = used.LastRow().RowNumber();
        var lastCol = used.LastColumn().ColumnNumber();

        var headers = new Dictionary<int, string>();
        for (var c = 1; c <= lastCol; c++)
        {
            var h = ws.Cell(firstRow, c).GetString().Trim();
            if (h.Length > 0) headers[c] = h;
        }

        var result = new List<(int, IReadOnlyDictionary<string, string?>)>();
        for (var r = firstRow + 1; r <= lastRow; r++)
        {
            var values = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var (c, h) in headers) values[h] = ReadCell(ws.Cell(r, c));
            if (values.Values.All(string.IsNullOrWhiteSpace)) continue;
            result.Add((r, values));
        }
        return result;
    }

    private static string? ReadCell(IXLCell cell)
    {
        if (cell.IsEmpty()) return null;
        return cell.DataType switch
        {
            XLDataType.DateTime => cell.GetDateTime().ToString("yyyy-MM-dd"),
            XLDataType.Number => cell.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
            _ => cell.GetString().Trim(),
        };
    }

    private static void SetValue(IXLCell cell, object? value)
    {
        switch (value)
        {
            case null: break;
            case decimal d: cell.Value = d; cell.Style.NumberFormat.Format = "#,##0"; break;
            case int i: cell.Value = i; break;
            case long l: cell.Value = l; break;
            case double db: cell.Value = db; break;
            case DateOnly date: cell.Value = date.ToDateTime(TimeOnly.MinValue); cell.Style.DateFormat.Format = "dd/MM/yyyy"; break;
            case DateTime dt: cell.Value = dt; cell.Style.DateFormat.Format = "dd/MM/yyyy"; break;
            case bool b: cell.Value = b ? "Yes" : "No"; break;
            default: cell.Value = value.ToString(); break;
        }
    }

    private static string SafeName(string name)
    {
        var clean = new string(name.Where(c => !"[]:*?/\\".Contains(c)).ToArray());
        return clean.Length > 31 ? clean[..31] : clean;
    }
}
