using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shell;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Lunaris
{
    internal sealed class IconEditor : Window, Forms.IWin32Window
    {
        private IconDesign draft;
        private bool reset;
        private readonly IconDesign initial;
        private readonly bool customized;
        private readonly Func<double,UIElement> original;
        private static readonly Lazy<Style> SliderStyle = new Lazy<Style>(delegate {
            using (var stream = typeof(IconEditor).Assembly.GetManifestResourceStream("Lunaris.Preferences.xaml"))
                return (Style)((FrameworkElement)XamlReader.Load(stream)).Resources[typeof(Slider)];
        });
        private readonly List<Action> highlights = new List<Action>();
        private readonly Border preview = new Border(), dockPreview = new Border();
        private readonly StackPanel options = new StackPanel();
        private FrameworkElement glyphs, letters, imageAction;
        private TextBox baseColor, inkColor;
        private Button save;
        internal IconDesign Result { get { return reset ? null : draft; } }
        IntPtr Forms.IWin32Window.Handle { get { return new WindowInteropHelper(this).Handle; } }

        internal IconEditor(string name, IconDesign design, Func<double,UIElement> original, bool customized)
        {
            this.initial = design; this.customized = customized;
            this.original = original; draft = design.Copy();
            Title = Loc.Get("IconEditorTitle");
            Width = 696; Height = 624; WindowStartupLocation = WindowStartupLocation.CenterScreen;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.None; AllowsTransparency = true;
            Background = Brushes.Transparent; Foreground = Appearance.Text; FontFamily = UiFonts.Text;
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight=0, GlassFrameThickness=new Thickness(0),
                ResizeBorderThickness=new Thickness(10), UseAeroCaptionButtons=false });
            Resources["Track"] = Appearance.Muted; Resources["On"] = Appearance.Accent;
            Resources["Accent"] = Appearance.Accent; Resources["Panel"] = Appearance.Panel;
            Resources["Rule"] = Appearance.Border; Resources["Ink"] = Appearance.Text; Resources["Muted"] = Appearance.Muted;
            Resources["Hover"] = Appearance.Selection; Resources["Press"] = Appearance.Border;
            UseLayoutRounding = true;
            Visuals.Identify(this,"IconEditor",Title);
            var layout = new Grid { Margin = new Thickness(16) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var heading = Label(name,DesignTokens.Title); heading.FontFamily = UiFonts.Display;
            heading.TextTrimming = TextTrimming.CharacterEllipsis;
            heading.Margin = new Thickness(0,0,0,12); layout.Children.Add(heading);

            var body = new Grid(); Grid.SetRow(body,1); layout.Children.Add(body);
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(0.95,GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2,GridUnitType.Star) });
            var stage = new Grid { Margin = new Thickness(8,12,8,12) };
            stage.RowDefinitions.Add(new RowDefinition());
            stage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            stage.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            preview.VerticalAlignment = VerticalAlignment.Center;
            preview.HorizontalAlignment = HorizontalAlignment.Center;
            stage.Children.Add(preview);
            var dockLabel = Label(Loc.Get("IconDockPreview"),12);
            dockLabel.HorizontalAlignment = HorizontalAlignment.Center; dockLabel.Foreground = Appearance.Muted;
            Grid.SetRow(dockLabel,1); stage.Children.Add(dockLabel);
            dockPreview.HorizontalAlignment = HorizontalAlignment.Center;
            dockPreview.Margin = new Thickness(0,6,0,4);
            Grid.SetRow(dockPreview,2); stage.Children.Add(dockPreview);
            var card = new Border { Background = Appearance.Panel, BorderBrush = Appearance.Border, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12), Child = stage, Margin = new Thickness(0,0,12,0), ClipToBounds = true };
            body.Children.Add(card);

            var scroll = new ScrollViewer { Content = options, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Padding = new Thickness(0,0,5,2) };
            var controls = new Border { Child=scroll, Padding=new Thickness(8), CornerRadius=new CornerRadius(12),
                Background=Appearance.Panel, BorderBrush=Appearance.Border, BorderThickness=new Thickness(1) };
            Grid.SetColumn(controls,1); body.Children.Add(controls);
            var footer = new DockPanel { LastChildFill = false, Margin = new Thickness(0,14,0,0) };
            Grid.SetRow(footer,2); layout.Children.Add(footer);
            var restore = ActionButton("Reset",Loc.Get("IconOriginal"),delegate {
                reset = true;
                draft = IconDesign.Default(draft.Key,design.Shape == "folder");
                BuildOptions(); Refresh();
            });
            DockPanel.SetDock(restore,Dock.Left); footer.Children.Add(restore);
            save = ActionButton("Save",Loc.Get("Save"),delegate { DialogResult = true; });
            save.IsDefault = true; save.Background = Appearance.Accent;
            Color accent = Appearance.Accent.Color;
            ((TextBlock)save.Content).Foreground = SystemParameters.HighContrast ? SystemColors.HighlightTextBrush :
                .2126*accent.ScR + .7152*accent.ScG + .0722*accent.ScB > .179 ? Brushes.Black : Brushes.White;
            DockPanel.SetDock(save,Dock.Right); footer.Children.Add(save);
            var cancel = ActionButton("Cancel",Loc.Get("Cancel"),delegate { DialogResult = false; });
            cancel.IsCancel = true; DockPanel.SetDock(cancel,Dock.Right); footer.Children.Add(cancel);
            var chrome = new DockPanel();
            var toolbar = new Grid { MinHeight=40, Background=Brushes.Transparent };
            toolbar.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                if (e.ButtonState == MouseButtonState.Pressed) DragMove();
            };
            var caption = Label(Title,14); caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.FontWeight = FontWeights.SemiBold; toolbar.Children.Add(caption);
            var close = Visuals.Button("IconEditor.Close",Loc.Get("Close"));
            close.Content = Label("×",22); ((TextBlock)close.Content).TextAlignment=TextAlignment.Center;
            close.Width=32; close.Height=32; close.HorizontalAlignment=HorizontalAlignment.Right; close.Margin=new Thickness(8,0,8,0);
            close.Click += delegate { DialogResult=false; }; toolbar.Children.Add(close);
            var titleBar = new Border { Child=toolbar, Background=Appearance.Panel, BorderBrush=Appearance.Border,
                BorderThickness=new Thickness(0,0,0,1), CornerRadius=new CornerRadius(16,16,0,0) };
            DockPanel.SetDock(titleBar,Dock.Top); chrome.Children.Add(titleBar); chrome.Children.Add(layout);
            Content = new Border { Child=chrome, Margin=new Thickness(10), CornerRadius=new CornerRadius(16),
                Background=Appearance.Surface, BorderBrush=Appearance.Border, BorderThickness=new Thickness(1),
                Effect=SystemParameters.HighContrast ? null : Visuals.Shadow(12,3,.32) };
            BuildOptions(); Refresh();
        }

        private static TextBlock Label(string caption, double size)
        {
            return new TextBlock { Text = caption, FontSize = size * Appearance.TextScale, FontFamily = UiFonts.Text, Foreground = Appearance.Text,
                VerticalAlignment = VerticalAlignment.Center };
        }

        private static Button ActionButton(string id, string caption, Action invoke)
        {
            var b = Visuals.Button("IconEditor."+id,caption);
            var text = Label(caption,14); text.HorizontalAlignment = HorizontalAlignment.Center;
            text.Margin = new Thickness(8,4,8,4); b.Content = text;
            b.Margin = new Thickness(2); b.Background = Appearance.Panel;
            b.Click += delegate { invoke(); };
            return b;
        }

        private void Heading(string caption)
        {
            var label = Label(caption,14);
            label.FontWeight = FontWeights.SemiBold;
            label.Margin = new Thickness(2,8,0,3); options.Children.Add(label);
        }

        private Button Choice(string id, string caption, Func<bool> selected, Action choose)
        {
            var b = ActionButton(id, caption, delegate { choose(); Changed(); });
            highlights.Add(delegate { MarkChoice(b,selected()); });
            return b;
        }

        private static void MarkChoice(Button choice, bool selected)
        {
            choice.Background = selected ? Appearance.Selection : Appearance.Panel;
            choice.BorderBrush = Appearance.Accent;
            choice.BorderThickness = new Thickness(selected && SystemParameters.HighContrast ? 1 : 0);
            System.Windows.Automation.AutomationProperties.SetItemStatus(choice, selected ? Loc.Get("Selected") : "");
        }

        private void BuildOptions()
        {
            options.Children.Clear(); highlights.Clear();
            Heading(Loc.Get("IconShape"));
            var shapes = new WrapPanel(); options.Children.Add(shapes);
            foreach (string shape in new[]{"folder","tile","none"})
                shapes.Children.Add(Choice("Shape."+shape,Loc.Get("IconShape."+shape),()=>draft.Shape==shape,()=>draft.Shape=shape));

            var colors = new UniformGrid { Rows=1, Columns=2, Margin=new Thickness(0,5,0,0) };
            options.Children.Add(colors);
            baseColor = ColorField(colors,"BaseColor",Loc.Get("IconBaseColor"),() => draft.BaseColor,value => draft.BaseColor=value);
            inkColor = ColorField(colors,"InkColor",Loc.Get("IconInkColor"),() => draft.InkColor,value => draft.InkColor=value);

            Heading(Loc.Get("IconForeground"));
            var modes = new WrapPanel(); options.Children.Add(modes);
            modes.Children.Add(Choice("Symbol",Loc.Get("IconSymbol"),()=>draft.Foreground=="symbol",()=>draft.Foreground="symbol"));
            modes.Children.Add(Choice("TextMode",Loc.Get("IconText"),()=>draft.Foreground=="text",()=>draft.Foreground="text"));
            var imageMode = ActionButton("ImageMode",Loc.Get("IconImage"),delegate {
                if (String.IsNullOrEmpty(draft.ImagePng)) Import(); else { draft.Foreground="image"; Changed(); }
            });
            highlights.Add(delegate { MarkChoice(imageMode,draft.Foreground=="image"); });
            modes.Children.Add(imageMode);

            var gallery = new UniformGrid { Columns=8, Margin=new Thickness(0,3,0,1) };
            foreach (var key in IconGlyphs.Names)
            {
                string caption = Loc.Get("IconGlyph."+key);
                var button = Choice("Glyph."+key,caption,()=>draft.Glyph==key,()=>draft.Glyph=key);
                var drawing = IconDesign.Default("",false); drawing.Shape="none"; drawing.Glyph=key;
                drawing.Size=90; drawing.InkColor=Appearance.Text.Color.ToString().Substring(3).Insert(0,"#");
                var art = new Border { Child=drawing.Render(21), HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center, Padding=new Thickness(0,3,0,3) };
                button.Content=art; gallery.Children.Add(button);
            }
            glyphs=gallery; options.Children.Add(glyphs);

            var input = Field("IconEditor.Text",Loc.Get("IconText"),draft.Text);
            input.Margin = new Thickness(2,5,2,5); input.MaxLength = 32;
            input.TextChanged += delegate { draft.Text=IconDesign.ShortText(input.Text); Changed(); };
            input.LostKeyboardFocus += delegate { if (input.Text!=draft.Text) input.Text=draft.Text; };
            letters=input; options.Children.Add(letters);

            imageAction=ActionButton("Import",Loc.Get("IconImport"),Import);
            options.Children.Add(imageAction);
            Heading(Loc.Get("IconPlacement"));
            AddSlider("Size",Loc.Get("IconSymbolSize"),20,100,draft.Size,n=>draft.Size=n);
            AddSlider("OffsetX",Loc.Get("IconHorizontal"),-35,35,draft.OffsetX,n=>draft.OffsetX=n);
            AddSlider("OffsetY",Loc.Get("IconVertical"),-35,35,draft.OffsetY,n=>draft.OffsetY=n);
        }

        private static TextBox Field(string id, string caption, string text)
        {
            var input = new TextBox { Text=text, Background=Appearance.Panel, Foreground=Appearance.Text,
                BorderBrush=Appearance.Border, CaretBrush=Appearance.Text, Padding=new Thickness(5,4,5,4),
                VerticalContentAlignment=VerticalAlignment.Center, FontFamily=UiFonts.Text,FontSize=DesignTokens.Body*Appearance.TextScale };
            Visuals.Identify(input,id,caption); return input;
        }

        private TextBox ColorField(Panel parent,string id,string caption,Func<string> read,Action<string> write)
        {
            var stack=new StackPanel { Margin=new Thickness(2) }; parent.Children.Add(stack);
            stack.Children.Add(Label(caption,12));
            var row=new DockPanel { Margin=new Thickness(0,3,0,0) }; stack.Children.Add(row);
            var field=Field("IconEditor."+id,caption,read()); field.MaxLength=7;
            field.FontSize=DesignTokens.Caption*Appearance.TextScale; field.Foreground=Appearance.Muted;
            var pick=Visuals.Button("IconEditor.Pick"+id,Loc.Format("PickColor",caption));
            pick.Width=36; pick.MinHeight=28; pick.Margin=new Thickness(0,0,4,0);
            var swatch = new Border { Background=Visuals.Brush(read()), BorderBrush=Appearance.Muted,
                BorderThickness=new Thickness(1), CornerRadius=new CornerRadius(8), Margin=new Thickness(2) };
            pick.Content=swatch; DockPanel.SetDock(pick,Dock.Left);
            pick.Click+=delegate {
                Color c=Visuals.Brush(read()).Color;
                using (var chooser=new Forms.ColorDialog { FullOpen=true, Color=System.Drawing.Color.FromArgb(c.R,c.G,c.B) })
                    if (chooser.ShowDialog(this)==Forms.DialogResult.OK)
                        field.Text=String.Format("#{0:X2}{1:X2}{2:X2}",chooser.Color.R,chooser.Color.G,chooser.Color.B);
            };
            row.Children.Add(pick); row.Children.Add(field);
            field.TextChanged+=delegate {
                string color=Hex(field);
                if (color!=null) { write(color); swatch.Background=Visuals.Brush(color); }
                field.BorderBrush=color==null ? Visuals.Brush("#CD624D") : Appearance.Border;
                Changed();
            };
            return field;
        }

        private static string Hex(TextBox field)
        {
            string value=field.Text.Trim();
            return UserSettings.NormalizeColor(value.Length==6 ? "#"+value : value,null);
        }

        private void AddSlider(string id,string caption,int min,int max,int initial,Action<int> change)
        {
            var row=new DockPanel { Margin=new Thickness(2,3,2,1) };
            var label=Label(caption,12); label.Width=Math.Min(160,112*Appearance.TextScale); label.TextWrapping=TextWrapping.Wrap;
            DockPanel.SetDock(label,Dock.Left); row.Children.Add(label);
            var amount=Label(initial+"%",12); amount.Width=37*Appearance.TextScale; amount.TextAlignment=TextAlignment.Right;
            DockPanel.SetDock(amount,Dock.Right); row.Children.Add(amount);
            var slider=new Slider { Minimum=min,Maximum=max,Value=initial,SmallChange=1,TickFrequency=1,
                Style=SliderStyle.Value,IsSnapToTickEnabled=true,VerticalAlignment=VerticalAlignment.Center,MinHeight=26 };
            Visuals.Identify(slider,"IconEditor."+id,caption);
            slider.ValueChanged+=delegate { int n=(int)Math.Round(slider.Value); change(n); amount.Text=n+"%"; Changed(); };
            row.Children.Add(slider); options.Children.Add(row);
        }

        private void Import()
        {
            var chooser=new OpenFileDialog { Title=Loc.Get("IconImport"),Filter="PNG / ICO (*.png;*.ico)|*.png;*.ico",CheckFileExists=true };
            if (chooser.ShowDialog(this)!=true) return;
            try
            {
                draft.ImagePng=IconDesign.ImportImage(chooser.FileName); draft.Foreground="image"; Changed();
            }
            catch (Exception ex)
            {
                if (!(ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException ||
                    ex is FormatException || ex is ArgumentException || ex is System.Runtime.InteropServices.COMException)) throw;
                MessageBox.Show(this,Loc.Get("IconImportError"),Title,MessageBoxButton.OK,MessageBoxImage.Information);
            }
        }

        private void Changed() { reset=false; Refresh(); }

        private void Refresh()
        {
            foreach (var highlight in highlights) highlight();
            glyphs.Visibility=draft.Foreground=="symbol" ? Visibility.Visible : Visibility.Collapsed;
            letters.Visibility=draft.Foreground=="text" ? Visibility.Visible : Visibility.Collapsed;
            imageAction.Visibility=draft.Foreground=="image" ? Visibility.Visible : Visibility.Collapsed;
            bool changed = draft.Shape!=initial.Shape || draft.Foreground!=initial.Foreground || draft.Glyph!=initial.Glyph ||
                draft.Text!=initial.Text || draft.BaseColor!=initial.BaseColor || draft.InkColor!=initial.InkColor ||
                draft.Size!=initial.Size || draft.OffsetX!=initial.OffsetX || draft.OffsetY!=initial.OffsetY || draft.ImagePng!=initial.ImagePng;
            bool showOriginal = reset || (!customized && !changed);
            preview.Child=showOriginal ? original(122) : draft.Render(122);
            dockPreview.Child=showOriginal ? original(40) : draft.Render(40);
            save.IsEnabled=reset ? customized : changed && Hex(baseColor)!=null && Hex(inkColor)!=null &&
                (draft.Foreground!="text" || !String.IsNullOrWhiteSpace(draft.Text));
        }
    }
}
