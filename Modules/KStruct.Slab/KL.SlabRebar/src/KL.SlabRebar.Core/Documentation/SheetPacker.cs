using System;
using System.Collections.Generic;
using KL.SlabRebar.Core.Models;

namespace KL.SlabRebar.Core.Documentation
{
    public sealed class SheetPacker
    {
        public SheetLayoutResult Pack(
            string sheetNumber,
            string sheetName,
            double sheetWidthMm,
            double sheetHeightMm,
            double marginMm,
            double gapMm,
            IReadOnlyList<ViewportItem> items)
        {
            var result = new SheetLayoutResult
            {
                SheetNumber = sheetNumber,
                SheetName = sheetName,
                SheetWidthMm = sheetWidthMm,
                SheetHeightMm = sheetHeightMm
            };

            if (items == null || items.Count == 0) return result;

            double usableMaxX = sheetWidthMm - marginMm;
            double usableMaxY = sheetHeightMm - marginMm;
            double cursorX = marginMm;
            double cursorY = marginMm;
            double rowHeight = 0;

            foreach (var item in items)
            {
                if (cursorX + item.WidthMm > usableMaxX && cursorX > marginMm)
                {
                    cursorX = marginMm;
                    cursorY += rowHeight + gapMm;
                    rowHeight = 0;
                }

                bool outOfBounds = (cursorX + item.WidthMm > usableMaxX) || (cursorY + item.HeightMm > usableMaxY);
                result.PlacedViewports.Add(new PlacedViewport
                {
                    ViewId = item.ViewId,
                    Title = item.Title,
                    X = cursorX,
                    Y = cursorY,
                    WidthMm = item.WidthMm,
                    HeightMm = item.HeightMm,
                    OutOfBounds = outOfBounds
                });

                if (outOfBounds)
                {
                    result.Diagnostics.Add(new ReviewResult
                    {
                        Severity = ReviewSeverity.Warning,
                        Code = "SHEET_VIEWPORT_OOB",
                        Message = $"Viewport '{item.Title}' vượt khung giấy {sheetNumber}.",
                        AffectedIds = new List<string> { item.ViewId }
                    });
                }

                cursorX += item.WidthMm + gapMm;
                rowHeight = Math.Max(rowHeight, item.HeightMm);
            }

            return result;
        }
    }
}
