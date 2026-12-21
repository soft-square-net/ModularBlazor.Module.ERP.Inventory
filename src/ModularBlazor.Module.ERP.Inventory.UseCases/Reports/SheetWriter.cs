using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace ModularBlazor.Module.ERP.Inventory.UseCases.Reports;

/// <summary>
/// One sheet as an .xlsx workbook. Numbers are numbers, so Excel can add them; text is written as text, never as a
/// formula. Only what an export needs, so the module carries no spreadsheet library.
/// </summary>
public static class SheetWriter
{
    private const string Main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relations = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";

    public static byte[] Write(IEnumerable<object?[]> rows, bool rightToLeft)
    {
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            Part(zip, "[Content_Types].xml",
                "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                "</Types>");
            Part(zip, "_rels/.rels",
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                $"<Relationship Id=\"rId1\" Type=\"{Relations}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
            Part(zip, "xl/workbook.xml",
                $"<workbook xmlns=\"{Main}\" xmlns:r=\"{Relations}\"><sheets><sheet name=\"Report\" sheetId=\"1\" r:id=\"rId1\"/></sheets></workbook>");
            Part(zip, "xl/_rels/workbook.xml.rels",
                "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                $"<Relationship Id=\"rId1\" Type=\"{Relations}/worksheet\" Target=\"worksheets/sheet1.xml\"/></Relationships>");

            var sheet = new StringBuilder($"<worksheet xmlns=\"{Main}\">");
            sheet.Append("<sheetViews><sheetView workbookViewId=\"0\"").Append(rightToLeft ? " rightToLeft=\"1\"" : "")
                .Append("/></sheetViews><sheetData>");
            foreach (var row in rows)
            {
                sheet.Append("<row>");
                foreach (var cell in row)
                {
                    if (cell is decimal or int)
                        sheet.Append("<c><v>").Append(Convert.ToString(cell, CultureInfo.InvariantCulture)).Append("</v></c>");
                    else if (cell is null)
                        sheet.Append("<c/>");
                    else
                    {
                        var text = cell is DateOnly date ? date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : cell.ToString()!;
                        sheet.Append("<c t=\"inlineStr\"><is><t>").Append(SecurityElement.Escape(Clean(text))).Append("</t></is></c>");
                    }
                }
                sheet.Append("</row>");
            }
            Part(zip, "xl/worksheets/sheet1.xml", sheet.Append("</sheetData></worksheet>").ToString());
        }
        return stream.ToArray();
    }

    /// <summary>Drops the control characters XML cannot hold.</summary>
    private static string Clean(string text) => new([.. text.Where(c => c >= ' ' || c is '\t' or '\n')]);

    private static void Part(ZipArchive zip, string name, string xml)
    {
        using var writer = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false));
        writer.Write(xml);
    }
}
