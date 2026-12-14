using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Lunaris
{
    internal sealed partial class LaunchSurface
    {
        private static readonly string[] Utilities = { "calculator", "calc.exe", "калькулятор", "clock", "часы", "терминал",
            "terminal", "cmd", "powershell", "параметры", "settings", "notepad", "блокнот", "snipping", "ножницы",
            "taskmgr", "диспетчер задач", "charmap", "таблица символов", "regedit", "проводник", "explorer",
            "быстрая помощь", "quick assist", "security", "безопасность", "control panel", "панель управления",
            "windowsalarms", "controlpanel", "screensketch", "quickassist", "sechealthui" };
        private static readonly string[] Media = { "photo", "фотограф", "paint", "camera", "камера", "music",
            "музыка", "player", "плеер", "проигрыватель", "video", "видео", "clipchamp", "spotify",
            "подкаст", "podcast", "recorder", "звукозапись", "vlc", "photoshop", "lightroom",
            "foto", "musik", "música", "kamera", "cámara", "照片", "相机", "音乐", "视频" };

        private void BuildPills()
        {
            pills.Children.Clear();
            AddPill("All",Loc.Get("All"));
            AddPill("Pinned",Loc.Get("Pinned"));
            AddPill("Open",Loc.Get("OpenApps"));
            AddPill("Utilities",Loc.Get("Utilities"));
            AddPill("Media",Loc.Get("Media"));
        }

        private void AddPill(string id,string name)
        {
            bool active = category == id && !globalQuery;
            var pill = Visuals.Button("Launchpad.Category."+id,name);
            pill.ToolTip = null;
            pill.Margin = new Thickness(0,0,5,4);
            var text = Text(name,12);
            text.FontWeight = active ? FontWeights.SemiBold : FontWeights.Medium;
            text.Foreground = active ? Appearance.Text : Appearance.Muted;
            pill.Content = new Border { Child = text, Padding = new Thickness(10,3,10,4),
                CornerRadius = new CornerRadius(11), Background = active ?
                Translucent(Appearance.Selection,240) : Appearance.Glass == null ? Translucent(Appearance.Panel,138) : Appearance.Glass.Group,
                BorderThickness = new Thickness(1), BorderBrush = active ?
                Translucent(Appearance.Accent,125) : Translucent(Appearance.Muted,35) };
            AutomationProperties.SetItemStatus(pill,active ? Loc.Get("Selected") : "");
            pill.Click += delegate {
                if (id == "All" && folderId != LaunchLibrary.Root && !globalQuery) {
                    string child = folderId;
                    for (var node = library.Find(child); node != null && node.ParentId != LaunchLibrary.Root; node = library.Find(child))
                        child = node.ParentId;
                    Navigate(LaunchLibrary.Root, child);
                    return;
                }
                category = id; folderId = LaunchLibrary.Root; selected = 0; ResetSearch(); BuildPills(); RefreshCatalog(); Keyboard.Focus(search);
            };
            pills.Children.Add(pill);
        }

        private static bool Matches(AppEntry app,string[] terms)
        {
            string text = app.Name + " " + app.Id;
            return terms.Any(term => text.IndexOf(term,StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private string correctedQuery;

        internal void RefreshCatalog()
        {
            RefreshCatalog(null);
        }

        private void RefreshCatalog(string reveal)
        {
            navigation.Cancel();
            wheelRemainder = 0;
            string query = search.Text.Trim();
            if (globalQuery != (query.Length > 0)) { globalQuery = query.Length > 0; BuildPills(); }
            correctedQuery = null;
            var pins = ui.DockPins(true, out library);
            if (folderId != LaunchLibrary.Root && library.Find(folderId) == null) folderId = LaunchLibrary.Root;
            IEnumerable<LibraryItem> items;
            if (globalQuery)
            {
                var running = ui.Windows.Where(window => window.App != null).Select(window => window.App);
                var apps = ui.Catalog.Concat(pins.Where(pin => pin.App != null).Select(pin => pin.App)).Concat(running).Select(ForApp);
                items = LaunchSearch.Find(library.Folders().Concat(apps), query, out correctedQuery);
            }
            else
            {
                switch (category)
                {
                    case "Pinned":
                        items = pins.Where(pin => !pin.IsSeparator).Select(pin => pin.Folder ?? ForApp(pin.App));
                        break;
                    case "Open": items = ui.Windows.Where(w => w.App != null).Select(w => ForApp(w.App)); break;
                    case "Utilities": items = ui.Catalog.Where(app => Matches(app, Utilities)).Select(ForApp); break;
                    case "Media": items = ui.Catalog.Where(app => Matches(app, Media)).Select(ForApp); break;
                    default: items = library.Children(folderId); break;
                }
            }
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            results.Clear();
            results.AddRange(items.Where(item => seen.Add(item.Id)));
            UpdateFolderHeader();
            if (reveal != null) {
                int index = results.FindIndex(item => DesktopUi.IdEqual(item.Id, reveal));
                if (index >= 0) selected = index;
            }
            selected = Math.Max(0,Math.Min(selected,results.Count-1));
            RenderPage();
        }

        private void RenderPage()
        {
            grid.Children.Clear(); grid.ColumnDefinitions.Clear(); grid.RowDefinitions.Clear(); frames.Clear();
            for (int c=0;c<columns;c++) grid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int r=0;r<rows;r++) grid.RowDefinitions.Add(new RowDefinition());
            int start = Page * Capacity;
            for (int i=0;i<Math.Min(Capacity,results.Count-start);i++) {
                var item = results[start+i];
                var tile = Visuals.Button(item.IsFolder ? "Launchpad.Folder" : "Launchpad.App", item.Name,
                    keyboardOnlyFocus: !item.IsFolder);
                tile.Margin = new Thickness(2,1,2,1);
                var body = new StackPanel { HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
                var art = new Grid { Width=iconSize+4,Height=iconSize+2 };
                var icon = IconForItem(item);
                art.Children.Add(ui.IconArt(icon,iconSize));
                var status = item.IsFolder ? Loc.Get(item.IsSystem ? "WindowsFolder" : "PersonalFolder") : "";
                if (ui.Pinned(item.IsFolder ? DockItem.FolderPrefix + item.Id : item.App.Id)) {
                    var mark = Glyph("\uE718",8); mark.Foreground=Appearance.Muted;
                    var badge = new Border { Background=Appearance.Panel,BorderBrush=Translucent(Appearance.Muted,120),
                        BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Width=15,Height=15,
                        VerticalAlignment=VerticalAlignment.Bottom,HorizontalAlignment=HorizontalAlignment.Right,Child=mark,
                        Visibility=Visibility.Hidden,IsHitTestVisible=false };
                    art.Children.Add(badge);
                    Action updateBadge = delegate { badge.Visibility = tile.IsMouseOver || tile.IsKeyboardFocused
                        ? Visibility.Visible : Visibility.Hidden; };
                    tile.MouseEnter += delegate { updateBadge(); };
                    tile.MouseLeave += delegate { updateBadge(); };
                    tile.IsKeyboardFocusedChanged += delegate { updateBadge(); };
                    status = status.Length == 0 ? Loc.Get("IsPinned") : status + ", " + Loc.Get("IsPinned");
                }
                body.Children.Add(art);
                var name = Text(item.Name,DesignTokens.Caption); name.Width = Math.Max(30,cellWidth-12); name.Height=34*Appearance.TextScale;
                name.TextAlignment=TextAlignment.Center; name.Margin=new Thickness(0,5,0,0);
                name.TextWrapping=TextWrapping.Wrap; name.TextTrimming=TextTrimming.CharacterEllipsis;
                name.LineStackingStrategy=LineStackingStrategy.BlockLineHeight; name.LineHeight=16*Appearance.TextScale;
                body.Children.Add(name);
                var frame = new Border { CornerRadius=new CornerRadius(12), BorderThickness=new Thickness(1), Child=body,
                    VerticalAlignment=VerticalAlignment.Stretch,HorizontalAlignment=HorizontalAlignment.Stretch };
                int index = start+i;
                tile.Content=frame;
                tile.GotKeyboardFocus += delegate { selected=index; MarkSelection(); };
                tile.PreviewMouseDown += delegate { selected=index; MarkSelection(); };
                tile.Click += delegate { if (!dragging) { selected=index; MarkSelection(); OpenItem(item, art); } };
                AutomationProperties.SetItemStatus(tile,status);
                if (globalQuery && item.ParentId != LaunchLibrary.Root)
                    tile.ToolTip = Visuals.Tip(item.Name + "\n" + FolderPath(item.ParentId));
                ui.MarkIconButton(tile, icon);
                AttachLibraryMenu(tile, item);
                AttachLibraryDrag(tile, item);
                Grid.SetRow(tile,i/columns); Grid.SetColumn(tile,i%columns);
                frames.Add(frame); grid.Children.Add(tile);
            }
            empty.Visibility = results.Count==0 ? Visibility.Visible : Visibility.Collapsed;
            findFiles.Visibility = results.Count == 0 && globalQuery ? Visibility.Visible : Visibility.Collapsed;
            addToEmptyFolder.Visibility = results.Count == 0 && BrowsingFolder && folderId != LaunchLibrary.Root &&
                !ui.CatalogLoading ? Visibility.Visible : Visibility.Collapsed;
            if (results.Count==0)
                empty.Text = ui.CatalogLoading ? Loc.Get("LoadingApps") : ui.CatalogError!=null ?
                    Loc.Get("LoadAppsError") : globalQuery ? Loc.Get("NoResults") :
                    category=="Pinned" ? Loc.Get("NoPinned") :
                    category=="Open" ? Loc.Get("NoOpen") : folderId != LaunchLibrary.Root ? Loc.Get("EmptyFolder") : Loc.Get("NoApps");
            MarkSelection(); RenderPager();
        }

        private void MarkSelection()
        {
            bool keyboard = InputManager.Current.MostRecentInputDevice is KeyboardDevice;
            for(int i=0;i<frames.Count;i++) {
                bool chosen=i==selected%Capacity;
                bool folder=chosen && results[selected].IsFolder;
                frames[i].Background=chosen && (keyboard || folder) ? Appearance.Selection : Brushes.Transparent;
                frames[i].BorderBrush=folder ? Appearance.Accent : Brushes.Transparent;
            }
        }

        private void RenderPager()
        {
            pager.Children.Clear();
            if(Pages<=1)return;
            int first = Math.Max(0,Math.Min(Page-4,Pages-9));
            for(int i=first;i<Math.Min(first+9,Pages);i++) {
                int page=i;
                var b=Visuals.Button("Launchpad.Page."+(i+1),Loc.Format("Page", i+1, Pages));
                b.Width=24;
                AutomationProperties.SetItemStatus(b,i==Page ? Loc.Get("Selected") : "");
                b.Content=new Ellipse { Fill=i==Page ? Appearance.Text : Appearance.Muted,
                    Width=i==Page ? 8:5, Height=i==Page ? 8:5, HorizontalAlignment=HorizontalAlignment.Center,
                    VerticalAlignment=VerticalAlignment.Center };
                b.Click+=delegate { ChangePage(page-Page); }; pager.Children.Add(b);
            }
        }

        private void ChangePage(int delta)
        {
            int page=Math.Max(0,Math.Min(Page+delta,Pages-1));
            if(page!=Page) ChangeSelection(page*Capacity);
        }

        private void ChangeSelection(int index)
        {
            index = Math.Max(0, Math.Min(results.Count-1, index));
            int targetPage = index / Capacity;
            bool focusTile = grid.IsKeyboardFocusWithin;
            if (targetPage == Page) {
                selected = index; MarkSelection();
                if (focusTile && results.Count > 0) ((Button)grid.Children[index % Capacity]).Focus();
                return;
            }
            var move = targetPage > Page ? LaunchMove.NextPage : LaunchMove.PreviousPage;
            navigation.Change(move, new Point(.5,.5), delegate {
                selected = index; RenderPage();
                if (focusTile) ((Button)grid.Children[index % Capacity]).Focus();
            });
        }

        private void OnKey(object sender,KeyEventArgs e)
        {
            if (EditingFolder) {
                if (e.Key == Key.Escape) { CloseEditor(true); e.Handled = true; }
                else if (e.Key == Key.Enter && !(Keyboard.FocusedElement is Button) && editorSubmit != null) {
                    editorSubmit(); e.Handled = true;
                }
                return;
            }
            if (HandleLibraryKey(e)) return;
            // Leave word navigation and text selection to the focused search box.
            if (search.IsKeyboardFocused && search.Text.Length != 0 && (e.Key == Key.Left || e.Key == Key.Right) &&
                ((Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) != 0 || results.Count == 0)) return;
            int offset=0;
            switch(e.Key) {
                case Key.Escape: Dismiss(); break;
                case Key.Enter:
                    if(Keyboard.FocusedElement is Button)return;
                    if(results.Count>0) ((Button)grid.Children[selected % Capacity]).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    break;
                case Key.Left: offset=-1; break;
                case Key.Right: offset=1; break;
                case Key.Up: offset=-columns; break;
                case Key.Down: offset=columns; break;
                case Key.PageUp: ChangePage(-1); break;
                case Key.PageDown: ChangePage(1); break;
                case Key.Home:
                case Key.End:
                    if((Keyboard.Modifiers & ModifierKeys.Control)==0)return;
                    ChangeSelection(e.Key==Key.Home ? 0 : results.Count-1); break;
                case Key.Apps:
                    if(results.Count>0) {
                        var tile=(Button)grid.Children[selected%Capacity];
                        tile.ContextMenu.PlacementTarget=tile; tile.ContextMenu.IsOpen=true;
                    } break;
                case Key.F:
                    if((Keyboard.Modifiers & ModifierKeys.Control)==0)return;
                    Keyboard.Focus(search); search.SelectAll(); break;
                case Key.OemComma:
                    if((Keyboard.Modifiers & ModifierKeys.Control)==0)return;
                    ui.OpenPreferences(); break;
                default:return;
            }
            if(offset!=0 && results.Count>0) ChangeSelection(selected+offset);
            e.Handled=true;
        }
    }
}
