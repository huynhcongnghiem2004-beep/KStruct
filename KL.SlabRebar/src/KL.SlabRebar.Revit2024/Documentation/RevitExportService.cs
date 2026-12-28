using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Autodesk.Revit.DB;
using KL.SlabRebar.Application.Ports;
using KL.SlabRebar.Application.Services;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Revit2024.Documentation
{
    public sealed class RevitExportService : IExportService
    {
        private readonly Document _doc;

        public RevitExportService(Document doc)
        {
            _doc = doc ?? throw new ArgumentNullException(nameof(doc));
        }

        public string ExportBbsExcel(IReadOnlyList<BbsRow> rows, string outputPath)
        {
            return SimpleXlsxWriter.WriteBbsWorkbook(rows, outputPath);
        }

        public List<string> ExportSheetsPdf(IReadOnlyList<string> sheetNumbers, string outputDirectory)
        {
            var exported = new List<string>();
            Directory.CreateDirectory(outputDirectory);
            var sheets = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => sheetNumbers.Contains(s.SheetNumber))
                .Select(s => s.Id)
                .ToList();

            if (sheets.Count == 0) return exported;
            var opts = new PDFExportOptions { Combine = false, FileName = "KL_SlabRebar" };
            if (_doc.Export(outputDirectory, sheets, opts))
                exported.AddRange(Directory.GetFiles(outputDirectory, "*.pdf"));
            return exported;
        }

        public List<string> ExportSheetsDwg(IReadOnlyList<string> sheetNumbers, string outputDirectory)
        {
            var exported = new List<string>();
            Directory.CreateDirectory(outputDirectory);
            var sheets = new FilteredElementCollector(_doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => sheetNumbers.Contains(s.SheetNumber))
                .Select(s => s.Id)
                .ToList();

            if (sheets.Count == 0) return exported;
            var opts = new DWGExportOptions();
            if (_doc.Export(outputDirectory, "KL_SlabRebar", sheets, opts))
                exported.AddRange(Directory.GetFiles(outputDirectory, "*.dwg"));
            return exported;
        }
    }
}
