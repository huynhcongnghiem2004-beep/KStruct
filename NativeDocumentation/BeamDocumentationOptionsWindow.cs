using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Xml.Serialization;
using Autodesk.Revit.DB;
using SDK_HD.KStruct.RevitPreview;
using Color = System.Windows.Media.Color;
using Grid = System.Windows.Controls.Grid;
using Path = System.IO.Path;
using Rectangle = System.Windows.Shapes.Rectangle;
using Line = System.Windows.Shapes.Line;

namespace SDK_HD.KStruct.NativeDocumentation
{
    internal sealed class BeamDocumentationOptions
    {
        public ViewFamilyType SectionType { get; set; }
        public FamilySymbol TitleBlock { get; set; }
        public bool CreateLongitudinal { get; set; }
        public bool CreateCross { get; set; }
        public bool AddDimensions { get; set; }
        public bool AddRebarTags { get; set; }
        public FamilySymbol RebarTagSymbol { get; set; }
        public bool AddRebarSchedule { get; set; }
        public bool CreateCrossForMany { get; set; }
        public bool Create3D { get; set; }
        public ElementId ExistingSheetId { get; set; }
        public string SheetNumber { get; set; }
        public string SheetName { get; set; }
        public double ElevationOffsetMm { get; set; }
    }

    internal static class BeamDocumentationOptionsWindow
    {
        private sealed class TypeChoice
        {
            public Element Value { get; private set; }
            public string Label { get; private set; }
            public TypeChoice(Element value, string label) { Value=value; Label=label; }
        }

        public sealed class Template
        {
            public string Name { get; set; }
            public string SheetNumber { get; set; }
            public string SheetName { get; set; }
            public string TitleBlockName { get; set; }
            public string SectionTypeName { get; set; }
            public bool CreateLongitudinal { get; set; }
            public bool CreateCross { get; set; }
            public bool AddDimensions { get; set; }
            public bool AddRebarTags { get; set; } = true;
            public bool AddRebarSchedule { get; set; } = true;
            public bool Create3D { get; set; }
            public double ElevationOffsetMm { get; set; }
        }

        private static bool TryParseNumber(string text, out double value)
        {
            value = 0;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string normalized = text.Trim().Replace(',', '.');
            return double.TryParse(normalized,
                System.Globalization.NumberStyles.AllowLeadingSign | System.Globalization.NumberStyles.AllowDecimalPoint,
                System.Globalization.CultureInfo.InvariantCulture, out value) && !double.IsNaN(value) && !double.IsInfinity(value);
        }

        internal static BeamDocumentationOptions Show(IntPtr owner, IList<ViewFamilyType> sectionTypes, IList<FamilySymbol> titleBlocks, IList<ViewSheet> existingSheets, IList<FamilySymbol> rebarTagSymbols = null)
        {
            if (sectionTypes == null || sectionTypes.Count == 0) throw new InvalidOperationException("Project chưa có Section View Family Type.");
            if (titleBlocks == null || titleBlocks.Count == 0) throw new InvalidOperationException("Project chưa nạp Title Block Family Type.");

            bool isDark = FootingDrawingTheme.LoadIsDark();
            var window = new Window { Title="Bản vẽ dầm", Width=1500, Height=850, MinWidth=1120, MinHeight=680,
                ResizeMode=ResizeMode.CanResizeWithGrip, WindowStartupLocation=WindowStartupLocation.CenterOwner,
                ShowInTaskbar=false };
            FootingDrawingTheme.ApplyPalette(window.Resources, isDark);
            FootingDrawingTheme.RegisterStyles(window.Resources);
            window.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
            window.SetResourceReference(Window.ForegroundProperty, "ThemeText");
            var views = sectionTypes.Select(x=>new TypeChoice(x,x.Name)).ToList();
            var blocks = titleBlocks.Select(x=>new TypeChoice(x,x.FamilyName+": "+x.Name)).ToList();
            var cross = new CheckBox { Content="Mặt cắt ngang dầm", IsChecked=true, Margin=new Thickness(3,5,3,5) };
            var longitudinal = new CheckBox { Content="Mặt cắt dọc dầm", IsChecked=true, Margin=new Thickness(3,5,3,5) };
            var dimensions = new CheckBox { Content="Ghi kích thước", IsChecked=true, Margin=new Thickness(3,5,3,5) };
            var rebarTags = new CheckBox { Content="Tự động Tag cốt thép", IsChecked=true, Margin=new Thickness(3,5,3,5), ToolTip="Gắn tag kiểu Free-End ngang có khuỷu 90° giống cột và móng." };
            var tagChoices = (rebarTagSymbols ?? new List<FamilySymbol>()).Select(x => new TypeChoice(x, x.FamilyName + ": " + x.Name)).ToList();
            var rebarTagCombo = new ComboBox { ItemsSource=tagChoices, DisplayMemberPath="Label", SelectedIndex=tagChoices.Count > 0 ? 0 : -1, IsEnabled=tagChoices.Count > 0, Height=28, Margin=new Thickness(3,2,3,8), ToolTip="Chọn family/type Rebar Tag đang nạp trong dự án (dùng chung với cột và móng)." };
            var rebarSchedule = new CheckBox { Content="Tạo bảng thống kê thép dầm", IsChecked=true, Margin=new Thickness(3,5,3,5), ToolTip="Tự sinh ViewSchedule thống kê cốt thép (lọc theo Host Mark nếu dầm có Mark) và đặt lên bản vẽ." };
            var multipleCross = new CheckBox { Content="Mặt cắt ngang cho nhiều dầm", Margin=new Thickness(3,5,3,5) };
            var create3D = new CheckBox { Content="Tạo view 3D cốt thép dầm", IsChecked=false, Margin=new Thickness(3,5,3,5), ToolTip="Tạo view 3D cô lập theo hộp bao (Section Box) quanh dầm và đưa lên bản vẽ." };
            var titleBlock = new ComboBox { ItemsSource=blocks, DisplayMemberPath="Label", SelectedIndex=0, Height=30, Margin=new Thickness(3,4,3,8) };
            var sectionType = new ComboBox { ItemsSource=views, DisplayMemberPath="Label", SelectedIndex=0, Height=30, Margin=new Thickness(3,4,3,8) };
            var sheetNumber = new TextBox { Text="KC-D01", Height=29, Margin=new Thickness(3,4,3,8), Padding=new Thickness(7,4,7,4) };
            var sheetName = new TextBox { Text="Chi tiết dầm", Height=29, Margin=new Thickness(3,4,3,8), Padding=new Thickness(7,4,7,4) };
            var offset = new TextBox { Text="0", Height=29, Margin=new Thickness(3,4,3,8), Padding=new Thickness(7,4,7,4) };
            ElementId existingSheetId = null;
            var existingSheetButton = Button("Chọn bản vẽ hiện có",290);
            existingSheetButton.Click += (s,e) =>
            {
                var choices = (existingSheets ?? new List<ViewSheet>()).Select(x=>new TypeChoice(x,x.SheetNumber+"  ·  "+x.Name)).ToList();
                if (choices.Count==0) { MessageBox.Show(window,"Project chưa có bản vẽ để chọn.","KStruct - Bản vẽ dầm",MessageBoxButton.OK,MessageBoxImage.Information); return; }
                var picker=new Window{Title="Chọn bản vẽ hiện có",Owner=window,Width=440,Height=520,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                FootingDrawingTheme.ApplyPalette(picker.Resources, isDark);
                FootingDrawingTheme.RegisterStyles(picker.Resources);
                picker.SetResourceReference(Window.BackgroundProperty, "ThemeWindow");
                picker.SetResourceReference(Window.ForegroundProperty, "ThemeText");
                var list=new ListBox{ItemsSource=choices,DisplayMemberPath="Label",SelectedIndex=0,Margin=new Thickness(10)};
                var done=Button("Dùng bản vẽ này",150);
                done.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeAccent");
                done.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ThemeAccentBorder");
                done.Foreground = Brushes.White;
                var content=new DockPanel{Margin=new Thickness(6)}; DockPanel.SetDock(done,Dock.Bottom); content.Children.Add(done); content.Children.Add(list); picker.Content=content;
                done.Click+=(sender,args)=>{if(list.SelectedItem is TypeChoice chosen){existingSheetId=chosen.Value.Id;existingSheetButton.Content="Đang chọn: "+chosen.Label;picker.DialogResult=true;}};
                picker.ShowDialog();
            };
            var preview = new Canvas { MinHeight=480, ClipToBounds=true };
            var tabControl = new TabControl { Margin=new Thickness(0,10,8,0) };
            var drawingTab = new TabItem { Header="Drawing", Content=MakeDrawingTab(cross,longitudinal,titleBlock,sheetNumber,sheetName,sectionType,offset,dimensions,rebarTags,rebarTagCombo,rebarSchedule,multipleCross,create3D,existingSheetButton) };
            var detailTab = new TabItem { Header="Detail", Content=MakeInfoPage("Thiết lập chi tiết dầm", "Chọn tạo mặt cắt dọc để thể hiện chiều dài, vị trí gối và thép dọc. KStruct tạo view dựa trên hình học dầm đang chọn.") };
            var sectionTab = new TabItem { Header="Section", Content=MakeInfoPage("Thiết lập mặt cắt", "Chọn tạo mặt cắt ngang để thể hiện hình học tiết diện và cốt thép trong model. Kích thước dầm lấy từ cấu kiện Revit.") };
            var templatesTab = new TabItem { Header="Mẫu đã lưu", Content=MakeTemplateTab(window, titleBlocks, sectionTypes, titleBlock, sectionType, cross, longitudinal, dimensions, rebarTags, rebarSchedule, create3D, sheetNumber, sheetName, offset) };
            tabControl.Items.Add(drawingTab); tabControl.Items.Add(detailTab); tabControl.Items.Add(sectionTab); tabControl.Items.Add(templatesTab);

            var body = new Grid(); body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(340)}); body.ColumnDefinitions.Add(new ColumnDefinition{Width=new GridLength(1,GridUnitType.Star)});
            Grid.SetColumn(tabControl,0); body.Children.Add(tabControl);
            var previewCard = new Border{BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(6),Padding=new Thickness(14),Margin=new Thickness(8,10,10,0)};
            previewCard.SetResourceReference(Border.BackgroundProperty, "ThemeCard");
            previewCard.SetResourceReference(Border.BorderBrushProperty, "ThemeBorder");
            var previewGrid = new Grid(); previewGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto}); previewGrid.RowDefinitions.Add(new RowDefinition{Height=new GridLength(1,GridUnitType.Star)}); previewGrid.RowDefinitions.Add(new RowDefinition{Height=GridLength.Auto});
            var previewHeader = new DockPanel{Margin=new Thickness(2,2,2,10)};
            var previewHeading = new TextBlock{Text="XEM TRƯỚC BỐ TRÍ",FontWeight=FontWeights.SemiBold,VerticalAlignment=VerticalAlignment.Center};
            previewHeading.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            previewHeader.Children.Add(previewHeading);
            previewGrid.Children.Add(previewHeader);
            Grid.SetRow(preview,1); previewGrid.Children.Add(preview);
            var footnote=new TextBlock{Text="Sơ đồ minh họa; không theo tỷ lệ. Family tag và hình học thực tế được lấy từ model.",Margin=new Thickness(2,10,2,2)};
            footnote.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            Grid.SetRow(footnote,2); previewGrid.Children.Add(footnote); previewCard.Child=previewGrid; Grid.SetColumn(previewCard,1); body.Children.Add(previewCard);

            var root = new DockPanel { Margin=new Thickness(8) };
            var headerDock = new DockPanel { Margin=new Thickness(10,5,10,7) };
            var themeSelector = new ComboBox { Width=138, Height=28, VerticalAlignment=VerticalAlignment.Top, Margin=new Thickness(8,4,0,0) };
            themeSelector.Items.Add("Giao diện Sáng");
            themeSelector.Items.Add("Giao diện Tối");
            themeSelector.SelectedIndex = isDark ? 1 : 0;
            DockPanel.SetDock(themeSelector, Dock.Right);
            headerDock.Children.Add(themeSelector);

            var header = new StackPanel();
            var titleTxt = new TextBlock{Text="Bản vẽ dầm",FontSize=22,FontWeight=FontWeights.SemiBold};
            titleTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            var subTxt = new TextBlock{Text="Cấu hình bản vẽ • Xem trước trực quan",Margin=new Thickness(0,3,0,0)};
            subTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            var badgeTxt = new TextBlock{Text="BS-A1-25-BEAM-DX",FontWeight=FontWeights.SemiBold,Margin=new Thickness(0,8,0,0)};
            badgeTxt.SetResourceReference(TextBlock.ForegroundProperty, "ThemeBlueHeading");
            header.Children.Add(titleTxt); header.Children.Add(subTxt); header.Children.Add(badgeTxt);
            headerDock.Children.Add(header);
            DockPanel.SetDock(headerDock,Dock.Top); root.Children.Add(headerDock);

            var footer = new DockPanel{Margin=new Thickness(8,10,8,3),LastChildFill=false};
            var brand=new TextBlock{Text="KSTRUCT · Beam documentation",VerticalAlignment=VerticalAlignment.Center};
            brand.SetResourceReference(TextBlock.ForegroundProperty, "ThemeSubtle");
            DockPanel.SetDock(brand,Dock.Left); footer.Children.Add(brand);
            var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
            var cancel=Button("Đóng",76);
            var apply=Button("Áp dụng",98);
            apply.SetResourceReference(System.Windows.Controls.Control.BackgroundProperty, "ThemeAccent");
            apply.SetResourceReference(System.Windows.Controls.Control.BorderBrushProperty, "ThemeAccentBorder");
            apply.Foreground=Brushes.White;
            buttons.Children.Add(cancel); buttons.Children.Add(apply); DockPanel.SetDock(buttons,Dock.Right); footer.Children.Add(buttons); DockPanel.SetDock(footer,Dock.Bottom); root.Children.Add(footer); root.Children.Add(body);
            window.Content=root; new WindowInteropHelper(window).Owner=owner;
            Document previewDoc = sectionTypes.FirstOrDefault()?.Document ?? titleBlocks.FirstOrDefault()?.Document;
            ProjectTagSnapshot beamProjectTags = RevitProjectTagCatalog.ReadForCategory(previewDoc, BuiltInCategory.OST_StructuralFramingTags);
            Action draw=()=>DrawPreview(preview, titleBlock.SelectedItem as TypeChoice, sheetNumber.Text, sheetName.Text, cross.IsChecked==true, longitudinal.IsChecked==true, dimensions.IsChecked==true, beamProjectTags, isDark);
            themeSelector.SelectionChanged += (s, e) =>
            {
                isDark = themeSelector.SelectedIndex == 1;
                FootingDrawingTheme.ApplyPalette(window.Resources, isDark);
                FootingDrawingTheme.SaveIsDark(isDark);
                draw();
            };
            window.Loaded+=(s,e)=>draw(); window.SizeChanged+=(s,e)=>draw(); titleBlock.SelectionChanged+=(s,e)=>draw(); sheetNumber.TextChanged+=(s,e)=>draw(); sheetName.TextChanged+=(s,e)=>draw(); cross.Checked+=(s,e)=>draw(); cross.Unchecked+=(s,e)=>draw(); longitudinal.Checked+=(s,e)=>draw(); longitudinal.Unchecked+=(s,e)=>draw(); dimensions.Checked+=(s,e)=>draw(); dimensions.Unchecked+=(s,e)=>draw();
            cancel.Click+=(s,e)=>window.DialogResult=false;
            BeamDocumentationOptions result=null;
            apply.Click+=(s,e)=>
            {
                double mm;
                if (cross.IsChecked!=true && longitudinal.IsChecked!=true && create3D.IsChecked!=true) { MessageBox.Show(window,"Chọn ít nhất một loại mặt cắt hoặc view 3D.","KStruct - Bản vẽ dầm",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
                if (!TryParseNumber(offset.Text, out mm)) { MessageBox.Show(window,"Cao độ cách dầm phải là số.","KStruct - Bản vẽ dầm",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
                result=new BeamDocumentationOptions { SectionType=(sectionType.SelectedItem as TypeChoice)?.Value as ViewFamilyType, TitleBlock=(titleBlock.SelectedItem as TypeChoice)?.Value as FamilySymbol,
                    CreateCross=cross.IsChecked==true, CreateLongitudinal=longitudinal.IsChecked==true, AddDimensions=dimensions.IsChecked==true, AddRebarTags=rebarTags.IsChecked==true, RebarTagSymbol=(rebarTagCombo.SelectedItem as TypeChoice)?.Value as FamilySymbol, AddRebarSchedule=rebarSchedule.IsChecked==true, CreateCrossForMany=multipleCross.IsChecked==true, Create3D=create3D.IsChecked==true,
                    ExistingSheetId=existingSheetId,
                    SheetNumber=sheetNumber.Text.Trim(), SheetName=sheetName.Text.Trim(), ElevationOffsetMm=mm };
                if (result.SectionType==null || result.TitleBlock==null || string.IsNullOrWhiteSpace(result.SheetNumber) || string.IsNullOrWhiteSpace(result.SheetName)) { MessageBox.Show(window,"Chọn khung tên và kiểu mặt cắt, đồng thời nhập số/tên bản vẽ.","KStruct - Bản vẽ dầm",MessageBoxButton.OK,MessageBoxImage.Warning); return; }
                window.DialogResult=true;
            };
            return window.ShowDialog()==true ? result : null;
        }

        private static UIElement MakeDrawingTab(CheckBox cross, CheckBox longitudinal, ComboBox titleBlock, TextBox number, TextBox name, ComboBox viewType, TextBox offset, CheckBox dimensions, CheckBox rebarTags, ComboBox rebarTagCombo, CheckBox rebarSchedule, CheckBox many, CheckBox threeD, Button existingSheetButton)
        {
            var panel=new StackPanel{Margin=new Thickness(12)}; panel.Children.Add(cross); panel.Children.Add(longitudinal); panel.Children.Add(Label("Khung tên")); panel.Children.Add(titleBlock); panel.Children.Add(Label("Số bản vẽ")); panel.Children.Add(number); panel.Children.Add(Label("Tên bản vẽ")); panel.Children.Add(name); panel.Children.Add(Label("Kiểu cao độ")); panel.Children.Add(viewType); panel.Children.Add(Label("Cao độ cách dầm (mm)")); panel.Children.Add(offset); panel.Children.Add(dimensions); panel.Children.Add(rebarTags); panel.Children.Add(Label("Kiểu tag cốt thép")); panel.Children.Add(rebarTagCombo); panel.Children.Add(rebarSchedule); panel.Children.Add(many); panel.Children.Add(new CheckBox{Content="Pick gối tựa uốn dim",Margin=new Thickness(3,5,3,5),IsEnabled=false}); panel.Children.Add(threeD); panel.Children.Add(existingSheetButton); return new ScrollViewer{Content=panel,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        }
        private static UIElement MakeInfoPage(string heading,string text)
        {
            var title = new TextBlock{Text=heading,FontSize=16,FontWeight=FontWeights.SemiBold,Margin=new Thickness(2,2,2,12)};
            title.SetResourceReference(TextBlock.ForegroundProperty, "ThemeStrong");
            var body = new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap};
            body.SetResourceReference(TextBlock.ForegroundProperty, "ThemeMuted");
            return new StackPanel{Margin=new Thickness(14),Children={title,body}};
        }
        private static UIElement MakeTemplateTab(Window owner,IList<FamilySymbol> blocks,IList<ViewFamilyType> types,ComboBox block,ComboBox view,CheckBox cross,CheckBox longitudinal,CheckBox dimensions,CheckBox rebarTags,CheckBox rebarSchedule,CheckBox create3D,TextBox number,TextBox name,TextBox offset)
        {
            var panel=new StackPanel{Margin=new Thickness(12)}; panel.Children.Add(Label("Tên mẫu")); var templateName=new TextBox{Height=28,Margin=new Thickness(3)}; panel.Children.Add(templateName); var list=new ListBox{Height=300,Margin=new Thickness(3)}; panel.Children.Add(list); var save=Button("Lưu mẫu hiện tại",170); panel.Children.Add(save);
            void Reload(){list.Items.Clear();foreach(var x in ReadTemplates())list.Items.Add(x.Name);}
            save.Click+=(s,e)=>{if(string.IsNullOrWhiteSpace(templateName.Text)){MessageBox.Show(owner,"Nhập tên mẫu trước khi lưu.");return;}var c=new Template{Name=templateName.Text.Trim(),SheetNumber=number.Text,SheetName=name.Text,TitleBlockName=(block.SelectedItem as TypeChoice)?.Label,SectionTypeName=(view.SelectedItem as TypeChoice)?.Label,CreateCross=cross.IsChecked==true,CreateLongitudinal=longitudinal.IsChecked==true,AddDimensions=dimensions.IsChecked==true,AddRebarTags=rebarTags.IsChecked==true,AddRebarSchedule=rebarSchedule.IsChecked==true,Create3D=create3D.IsChecked==true,ElevationOffsetMm=TryParseNumber(offset.Text,out double d)?d:0};var all=ReadTemplates();all.RemoveAll(x=>x.Name==c.Name);all.Add(c);WriteTemplates(all);Reload();};
            list.SelectionChanged+=(s,e)=>{Template c=ReadTemplates().FirstOrDefault(x=>x.Name==(list.SelectedItem as string));if(c==null)return;number.Text=c.SheetNumber;name.Text=c.SheetName;cross.IsChecked=c.CreateCross;longitudinal.IsChecked=c.CreateLongitudinal;dimensions.IsChecked=c.AddDimensions;rebarTags.IsChecked=c.AddRebarTags;rebarSchedule.IsChecked=c.AddRebarSchedule;create3D.IsChecked=c.Create3D;offset.Text=c.ElevationOffsetMm.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture);block.SelectedIndex=Math.Max(0,blocks.ToList().FindIndex(x=>x.FamilyName+": "+x.Name==c.TitleBlockName));view.SelectedIndex=Math.Max(0,types.ToList().FindIndex(x=>x.Name==c.SectionTypeName));};
            Reload(); return new StackPanel{Children={panel}};
        }
        private static List<Template> ReadTemplates(){try{string p=TemplatePath();if(!File.Exists(p))return new List<Template>();using(var f=File.OpenRead(p))return ((TemplateList)new XmlSerializer(typeof(TemplateList)).Deserialize(f)).Items??new List<Template>();}catch{return new List<Template>();}}
        private static void WriteTemplates(List<Template> templates){try{string p=TemplatePath();Directory.CreateDirectory(Path.GetDirectoryName(p));using(var f=File.Create(p))new XmlSerializer(typeof(TemplateList)).Serialize(f,new TemplateList{Items=templates});}catch{}}
        [XmlRoot("BeamDocumentationTemplates")] public sealed class TemplateList{[XmlElement("Template")]public List<Template> Items{get;set;}=new List<Template>();}
        private static string TemplatePath()=>Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),"KStruct","BeamDocumentationTemplates.xml");
        private static TextBlock Label(string text){var tb=new TextBlock{Text=text,Margin=new Thickness(3,2,3,0)};tb.SetResourceReference(TextBlock.ForegroundProperty,"ThemeMuted");return tb;}
        private static Button Button(string text,double width)=>new Button{Content=text,Width=width,Height=30,Margin=new Thickness(3),Padding=new Thickness(6,3,6,3)};
        private static void DrawPreview(Canvas canvas,TypeChoice block,string number,string name,bool createCross,bool createLong,bool addDimensions,ProjectTagSnapshot projectTags,bool isDark)
        {
            RevitBeamDrawingPreviewRenderer.Render(canvas, new BeamDrawingPreviewInput
            {
                SheetNumber = number,
                SheetName = name,
                TitleBlockLabel = block?.Label,
                CreateLongitudinal = createLong,
                CreateCross = createCross,
                AddDimensions = addDimensions,
                ProjectTags = projectTags,
                IsDark = isDark
            });
        }
    }
}
