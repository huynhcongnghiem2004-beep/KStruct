using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
using Autodesk.Revit.DB;

namespace ColumnRebarPro.V3
{
    internal static class V3SectionReview
    {
        internal static List<Tuple<string, BitmapImage>> Render(
            Document doc, IList<V3SegmentWork> works, DeploymentSettingsFile settings)
        {
            var builder = new V3DrawingBuilder(settings, false, true);
            if (!builder.Enabled)
                throw new InvalidOperationException("Bật triển khai bản vẽ để xem mặt cắt.");
            builder.Validate(doc, works, validateSheet: false);
            var folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "KStruct-" + Guid.NewGuid().ToString("N")));
            try
            {
                using (var group = new TransactionGroup(doc, "KStruct - Xem trước mặt cắt"))
                {
                    group.Start();
                    try
                    {
                        List<View> sections;
                        ViewSection longitudinal;
                        using (var transaction = new Transaction(doc, "KStruct - Tạo mặt cắt xem trước"))
                        {
                            transaction.Start();
                            sections = builder.BuildSectionViews(doc, works, out longitudinal, labelReviewCuts: true);
                            if (transaction.Commit() != TransactionStatus.Committed)
                                throw new InvalidOperationException("Revit không tạo được mặt cắt xem trước.");
                        }
                        sections.Insert(0, longitudinal);
                        var images = new List<Tuple<string, BitmapImage>>();
                        for (int i = 0; i < sections.Count; i++)
                        {
                            string prefix = "section-" + i.ToString("D6");
                            var path = Path.Combine(folder.FullName, prefix + ".png");
                            using (var options = new ImageExportOptions
                            {
                                FilePath = path,
                                ExportRange = ExportRange.SetOfViews,
                                ZoomType = ZoomFitType.FitToPage,
                                PixelSize = 1200,
                                HLRandWFViewsFileType = ImageFileType.PNG,
                                ShadowViewsFileType = ImageFileType.PNG
                            })
                            {
                                options.SetViewsAndSheets(new[] { sections[i].Id });
                                doc.ExportImage(options);
                            }
                            var files = folder.GetFiles(prefix + "*.png");
                            if (files.Length != 1)
                                throw new InvalidOperationException("Không đọc được ảnh xuất từ Revit: " + sections[i].Name);
                            using (var stream = files[0].OpenRead())
                            {
                                var image = new BitmapImage();
                                image.BeginInit();
                                image.CacheOption = BitmapCacheOption.OnLoad;
                                image.StreamSource = stream;
                                image.EndInit();
                                image.Freeze();
                                images.Add(Tuple.Create(sections[i].Name, image));
                            }
                        }
                        return images;
                    }
                    finally
                    {
                        if (group.RollBack() != TransactionStatus.RolledBack)
                            throw new InvalidOperationException("Không hoàn tác được các mặt cắt xem trước.");
                    }
                }
            }
            finally
            {
                foreach (var file in folder.GetFiles()) file.Delete();
                folder.Delete();
            }
        }
    }
}
