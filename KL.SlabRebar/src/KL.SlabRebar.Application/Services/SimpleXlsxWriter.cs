using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Security;
using System.Text;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Application.Services
{
    /// <summary>
    /// Writes a minimal, standards-compliant OOXML .xlsx workbook with typed numeric columns
    /// using only System.IO.Compression (zero third-party NuGet dependencies).
    /// </summary>
    public static class SimpleXlsxWriter
    {
        public static string WriteBbsWorkbook(IReadOnlyList<BbsRow> rows, string outputPath)
        {
            if (string.IsNullOrWhiteSpace(outputPath)) throw new ArgumentException("Output path required.");
            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(outputPath)) File.Delete(outputPath);

            using (var fs = new FileStream(outputPath, FileMode.CreateNew, FileAccess.Write))
            using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
            {
                AddEntry(zip, "[Content_Types].xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
                    "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
                    "<Default Extension=\"xml\" ContentType=\"application/xml\"/>" +
                    "<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>" +
                    "<Override PartName=\"/xl/worksheets/sheet1.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>" +
                    "</Types>");

                AddEntry(zip, "_rels/.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
                    "</Relationships>");

                AddEntry(zip, "xl/workbook.xml",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\">" +
                    "<sheets><sheet name=\"BBS\" sheetId=\"1\" r:id=\"rId1\"/></sheets>" +
                    "</workbook>");

                AddEntry(zip, "xl/_rels/workbook.xml.rels",
                    "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
                    "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
                    "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet1.xml\"/>" +
                    "</Relationships>");

                AddEntry(zip, "xl/worksheets/sheet1.xml", BuildSheetXml(rows));
            }

            return outputPath;
        }

        private static string BuildSheetXml(IReadOnlyList<BbsRow> rows)
        {
            var sb = new StringBuilder();
            sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
            sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\"><sheetData>");

            var headers = new[] { "BarMark", "Partition", "BarType", "Shape", "Diameter_mm", "UnitLength_mm", "Quantity", "TotalLength_m", "EstimatedMass_kg", "Notes" };
            sb.Append("<row r=\"1\">");
            for (int c = 0; c < headers.Length; c++)
                sb.Append(InlineStringCell(c, 1, headers[c]));
            sb.Append("</row>");

            int r = 2;
            foreach (var row in rows ?? new List<BbsRow>())
            {
                sb.Append($"<row r=\"{r}\">");
                sb.Append(InlineStringCell(0, r, row.BarMark));
                sb.Append(InlineStringCell(1, r, row.Partition));
                sb.Append(InlineStringCell(2, r, row.BarType));
                sb.Append(InlineStringCell(3, r, row.ShapeKey.ToString()));
                sb.Append(NumberCell(4, r, row.DiameterMm));
                sb.Append(NumberCell(5, r, row.UnitLengthMm));
                sb.Append(NumberCell(6, r, row.Quantity));
                sb.Append(NumberCell(7, r, row.TotalLengthM));
                sb.Append(NumberCell(8, r, row.EstimatedMassKg));
                sb.Append(InlineStringCell(9, r, row.Notes));
                sb.Append("</row>");
                r++;
            }

            sb.Append("</sheetData></worksheet>");
            return sb.ToString();
        }

        private static string InlineStringCell(int colIdx, int rowIdx, string value)
        {
            string col = ((char)('A' + colIdx)).ToString();
            string esc = SecurityElement.Escape(value ?? string.Empty);
            return $"<c r=\"{col}{rowIdx}\" t=\"inlineStr\"><is><t>{esc}</t></is></c>";
        }

        private static string NumberCell(int colIdx, int rowIdx, double value)
        {
            string col = ((char)('A' + colIdx)).ToString();
            return $"<c r=\"{col}{rowIdx}\"><v>{value.ToString(CultureInfo.InvariantCulture)}</v></c>";
        }

        private static void AddEntry(ZipArchive zip, string path, string content)
        {
            var entry = zip.CreateEntry(path, CompressionLevel.Optimal);
            using (var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false)))
                writer.Write(content);
        }
    }
}
