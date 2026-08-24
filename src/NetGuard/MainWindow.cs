// ---------------------------------------------------------------------------
// NetGuard - MainWindow.cs  (Stage 7 + 12)
// Main window: custom borderless chrome, per-Windows backdrop (glass / flat /
// acrylic / mica), animated aurora decoration, header, search, filter chips,
// virtualized app list with one internet switch per row, toasts + busy ring.
//
// PART 1: construction & layout. PART 2 (MainWindow.Logic.cs): WndProc,
// scanning, firewall toggling, filtering, language/theme application.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using NetGuard.Core;
using NetGuard.Ui;

namespace NetGuard
{
    public partial class MainWindow : Window
    {
        // services & state
        private readonly OsInfo _os;
        private readonly Settings _settings;
        private VisualProfile _profile;
        private Palette _palette;
        private Color _accent;
        private ThemeMode _mode;
        private readonly TaskScheduler _ui;

        private readonly List<AppEntryVm> _all = new List<AppEntryVm>();
        private ObservableCollection<AppEntryVm> _visible = new ObservableCollection<AppEntryVm>();
        private string _filterText = "";
        private int _filterKind = 0;             // 0 all, 1 games, 2 running, 3 blocked
        private bool _viewOnly = false;
        private bool _closingNow = false;
        private bool _animateFill = false;
        private bool _fwAvailable = true;
        private bool? _fwEnabled = true;
        private int _rowLoads = 0;

        // chrome element refs
        private Grid _root;
        private Border _backdrop;
        private Canvas _aurora;
        private Border _caption;
        private TextBlock _titleText;
        private IconButton _btnLang;
        private IconButton _btnTheme;
        private IconButton _btnMin;
        private IconButton _btnMax;
        private Path _btnMaxIcon;
        private Path _btnRestoreIcon;
        private IconButton _btnClose;

        // header
        private TextBlock _tagline;
        private Border _osBadge;
        private TextBlock _osBadgeText;
        private Border _fwPill;
        private TextBlock _fwPillText;

        // toolbar
        private TextBox _search;
        private TextBlock _searchHint;
        private readonly List<Chip> _chips = new List<Chip>();
        private IconButton _btnRefresh;
        private IconButton _btnAdd;
        private IconButton _btnUnblockAll;

        // banner + list + footer
        private Border _banner;
        private TextBlock _bannerText;
        private ListBox _list;
        private DataTemplate _rowTemplate;
        private TextBlock _footerLeft;
        private TextBlock _footerRight;

        // overlays
        private Border _busyOverlay;
        private BusyRing _busyRing;
        private TextBlock _busyText;
        private ToastHost _toasts;
        private ConfirmModal _confirm;
        private Border _gate;                    // admin gate
        private System.Windows.Threading.DispatcherTimer _searchDebounce;

        public MainWindow(OsInfo os, Settings settings)
        {
            _os = os;
            _settings = settings;
            _ui = TaskScheduler.FromCurrentSyncContext();

            _mode = ThemeMgr.Resolve(_settings.Theme);
            _accent = Dwm.SystemAccent(os);
            _profile = VisualProfile.Resolve(os.Kind, os.Build, _settings.Graphics,
                SystemParameters.HighContrast, SystemParameters.IsRemoteSession);
            _palette = ThemeMgr.Build(_mode, _profile, _accent);

            // ------- window chrome per Windows release (Stage 6 wiring) -------
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;    // custom resize via WM_NCHITTEST
            MinWidth = 720; MinHeight = 540;
            Title = "NetGuard";
            FontFamily = new FontFamily("Segoe UI, Tahoma");
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;

            if (_settings.WindowMaximized) WindowState = WindowState.Maximized;
            else
            {
                Width = _settings.WindowWidth;
                Height = _settings.WindowHeight;
                WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            // Decide layering mode BEFORE the window is shown:
            //   Glass (Win7)  : non-layered + transparent bg + DwmExtendFrame
            //   Flat  (8/8.1) : non-layered + opaque gradient
            //   Acrylic (10)  : layered + transparent bg + composition accent
            //   Mica (11)     : non-layered + transparent bg + backdrop attr
            bool glassOk = _profile.Tier == VisualTier.Glass && Dwm.IsCompositionEnabled();
            if (_profile.Tier == VisualTier.Glass && !glassOk)
            {
                _profile = VisualProfile.Resolve(os.Kind, os.Build, GraphicsPref.Low,
                    SystemParameters.HighContrast, SystemParameters.IsRemoteSession);
            }

            switch (_profile.Tier)
            {
                case VisualTier.Glass:
                    AllowsTransparency = false;
                    Background = Brushes.Transparent;
                    break;
                case VisualTier.Acrylic:
                    AllowsTransparency = true;
                    Background = Brushes.Transparent;
                    break;
                case VisualTier.Mica:
                    AllowsTransparency = false;
                    Background = Brushes.Transparent;
                    break;
                default: // Flat
                    AllowsTransparency = false;
                    Background = new LinearGradientBrush(
                        Color.FromRgb(0x1A, 0x22, 0x30), Color.FromRgb(0x10, 0x15, 0x1E), 90.0);
                    if (_mode == ThemeMode.Light)
                        Background = new LinearGradientBrush(
                            Color.FromRgb(0xF6, 0xF8, 0xFC), Color.FromRgb(0xE7, 0xEC, 0xF3), 90.0);
                    break;
            }

            BuildUi();

            SourceInitialized += OnSourceInit;
            ContentRendered += OnReady;
            Loc.LanguageChanged += OnLanguageChanged;

            PreviewKeyDown += OnWindowKey;
        }

        // =====================================================================
        //  UI CONSTRUCTION
        // =====================================================================
        private void BuildUi()
        {
            _rowLoads = 0;
            _root = new Grid();
            Content = _root;
            RenderTransform = null;

            _backdrop = new Border();   // flat tier: gradient surface
            _backdrop.CornerRadius = new CornerRadius(0);
            if (_profile.Tier == VisualTier.Flat)
                _backdrop.Background = Background;
            else
                _backdrop.Background = Brushes.Transparent;
            _root.Children.Add(_backdrop);

            BuildAurora();
            BuildCaption();
            BuildBody();
            BuildOverlays();

            // entrance animation
            ScaleTransform sc = new ScaleTransform(0.97, 0.97);
            _root.RenderTransform = sc;
            _root.RenderTransformOrigin = new Point(0.5, 0.5);
            _root.Opacity = 0.0;
        }

        private void BuildAurora()
        {
            if (_profile.AuroraOpacity <= 0.0)
            {
                _aurora = null;
                return;
            }
            _aurora = new Canvas();
            _aurora.IsHitTestVisible = false;
            _aurora.ClipToBounds = true;

            Ellipse e1 = MakeAuroraBall(_palette.AuroraA, _profile);
            Ellipse e2 = MakeAuroraBall(_palette.AuroraB, _profile);
            Canvas.SetLeft(e1, 80); Canvas.SetTop(e1, 40);
            Canvas.SetLeft(e2, 420); Canvas.SetTop(e2, 180);
            _aurora.Children.Add(e1);
            _aurora.Children.Add(e2);
            _root.Children.Add(_aurora);

            if (_profile.AllowShadows)
            {
                DropShadowEffect fx = new DropShadowEffect();
                fx.BlurRadius = 50; fx.ShadowDepth = 0; fx.Opacity = 0.5;
                _aurora.Effect = fx;
            }

            // endless slow drift
            StartDrift(e1, 17000, -70, 60, 40);
            StartDrift(e2, 23000, 50, -80, -30);
        }

        private static Ellipse MakeAuroraBall(Brush brush, VisualProfile profile)
        {
            Ellipse e = new Ellipse();
            e.Width = 340; e.Height = 340;
            e.Fill = brush;
            e.IsHitTestVisible = false;
            return e;
        }

        private void StartDrift(Ellipse e, int ms, double dx, double dy, double startOffset)
        {
            TranslateTransform t = new TranslateTransform(startOffset, 0);
            e.RenderTransform = t;

            DoubleAnimation ax = new DoubleAnimation(startOffset, startOffset + dx, new Duration(TimeSpan.FromMilliseconds(ms)));
            ax.AutoReverse = true;
            ax.RepeatBehavior = RepeatBehavior.Forever;
            t.BeginAnimation(TranslateTransform.XProperty, ax);

            DoubleAnimation ay = new DoubleAnimation(0, dy, new Duration(TimeSpan.FromMilliseconds((int)(ms * 1.3))));
            ay.AutoReverse = true;
            ay.RepeatBehavior = RepeatBehavior.Forever;
            t.BeginAnimation(TranslateTransform.YProperty, ay);
        }

        private void BuildCaption()
        {
            _caption = new Border();
            _caption.Height = 44;
            _caption.VerticalAlignment = VerticalAlignment.Top;
            _caption.Background = Brushes.Transparent;
            _caption.BorderThickness = new Thickness(0, 0, 0, 1);
            _caption.BorderBrush = _palette.CardStroke;
            _caption.MouseLeftButtonDown += OnCaptionDown;
            Grid.SetRow(_caption, 0);
            _root.Children.Add(_caption);

            Grid g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            _caption.Child = g;

            // left: logo + title
            StackPanel left = new StackPanel();
            left.Orientation = Orientation.Horizontal;
            left.VerticalAlignment = VerticalAlignment.Center;
            left.Margin = new Thickness(14, 0, 0, 0);

            Path logo = Icons.Make("shield", _palette.Accent, 18);
            logo.VerticalAlignment = VerticalAlignment.Center;
            left.Children.Add(logo);

            _titleText = new TextBlock();
            _titleText.FontSize = 12.5;
            _titleText.FontWeight = FontWeights.SemiBold;
            _titleText.Foreground = _palette.TextMain;
            _titleText.VerticalAlignment = VerticalAlignment.Center;
            _titleText.Margin = new Thickness(8, 0, 0, 0);
            left.Children.Add(_titleText);
            g.Children.Add(left);

            // right: caption buttons
            StackPanel right = new StackPanel();
            right.Orientation = Orientation.Horizontal;
            right.VerticalAlignment = VerticalAlignment.Center;
            right.Margin = new Thickness(0, 0, 6, 0);
            Grid.SetColumn(right, 1);

            _btnLang = new IconButton("lang", 15, null, null, false);
            _btnLang.ApplyPalette(_palette);
            _btnLang.Click += OnLangClick;
            right.Children.Add(_btnLang);

            _btnTheme = new IconButton(_mode == ThemeMode.Dark ? "sun" : "moon", 15, null, null, false);
            _btnTheme.ApplyPalette(_palette);
            _btnTheme.Click += OnThemeClick;
            right.Children.Add(_btnTheme);

            _btnMin = new IconButton("min", 15, null, null, false);
            _btnMin.ApplyPalette(_palette);
            _btnMin.Click += delegate { WindowState = WindowState.Minimized; };
            right.Children.Add(_btnMin);

            _btnMax = new IconButton(null, 15, null, null, false);
            Grid maxGrid = new Grid();
            _btnMaxIcon = Icons.Make("max", _palette.TextMain, 14);
            _btnRestoreIcon = Icons.Make("restore", _palette.TextMain, 14);
            maxGrid.Children.Add(_btnMaxIcon);
            maxGrid.Children.Add(_btnRestoreIcon);
            _btnRestoreIcon.Visibility = Visibility.Collapsed;
            _btnMax.SetIconHost(maxGrid);
            _btnMax.ApplyPalette(_palette);
            _btnMax.Click += delegate { ToggleMaximize(); };
            right.Children.Add(_btnMax);

            _btnClose = new IconButton("close", 15, null, null, true);
            _btnClose.ApplyPalette(_palette);
            _btnClose.Click += delegate { Close(); };
            right.Children.Add(_btnClose);

            g.Children.Add(right);
        }

        private void BuildBody()
        {
            Grid body = new Grid();
            body.Margin = new Thickness(0, 44, 0, 0);
            body.VerticalAlignment = VerticalAlignment.Stretch;
            RowDefinition rContent = new RowDefinition() { Height = new GridLength(1, GridUnitType.Star) };
            RowDefinition rFooter = new RowDefinition() { Height = GridLength.Auto };
            body.RowDefinitions.Add(rContent);
            body.RowDefinitions.Add(rFooter);
            Grid.SetRow(body, 0);
            _root.Children.Add(body);

            Grid content = new Grid();
            content.Margin = new Thickness(18, 14, 18, 8);
            content.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Auto }); // header
            content.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Auto }); // toolbar
            content.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Auto }); // banner
            content.RowDefinitions.Add(new RowDefinition() { Height = new GridLength(1, GridUnitType.Star) }); // list
            Grid.SetRow(content, 0);
            body.Children.Add(content);

            // ---------------- header card ----------------
            Border header = new Border();
            header.CornerRadius = new CornerRadius(_profile.CardRadius + 4);
            header.Background = _palette.CardBg;
            header.BorderBrush = _palette.CardStroke;
            header.BorderThickness = new Thickness(1);
            header.Padding = new Thickness(18, 14, 18, 14);
            if (_profile.AllowShadows)
            {
                DropShadowEffect fx = new DropShadowEffect();
                fx.BlurRadius = 18; fx.ShadowDepth = 2; fx.Opacity = 0.25; fx.Direction = 270;
                header.Effect = fx;
            }
            Grid.SetRow(header, 0);
            content.Children.Add(header);

            Grid hg = new Grid();
            hg.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            hg.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            header.Child = hg;

            StackPanel headLeft = new StackPanel();
            headLeft.VerticalAlignment = VerticalAlignment.Center;

            StackPanel titleRow = new StackPanel();
            titleRow.Orientation = Orientation.Horizontal;

            Path logoBig = Icons.Make("shield", _palette.Accent, 26);
            logoBig.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(logoBig);

            TextBlock appTitle = new TextBlock();
            appTitle.Text = Loc.T("AppName");
            appTitle.FontSize = 21;
            appTitle.FontWeight = FontWeights.Bold;
            appTitle.Foreground = _palette.TextMain;
            appTitle.Margin = new Thickness(9, 0, 0, 0);
            appTitle.VerticalAlignment = VerticalAlignment.Center;
            titleRow.Children.Add(appTitle);

            _osBadge = new Border();
            _osBadge.CornerRadius = new CornerRadius(9);
            _osBadge.Background = _palette.AccentSoft;
            _osBadge.Padding = new Thickness(10, 3, 10, 3);
            _osBadge.Margin = new Thickness(12, 0, 0, 0);
            _osBadge.VerticalAlignment = VerticalAlignment.Center;
            _osBadgeText = new TextBlock();
            _osBadgeText.FontSize = 11;
            _osBadgeText.FontWeight = FontWeights.SemiBold;
            _osBadgeText.Foreground = _palette.TextMain;
            _osBadge.Child = _osBadgeText;
            titleRow.Children.Add(_osBadge);
            headLeft.Children.Add(titleRow);

            _tagline = new TextBlock();
            _tagline.FontSize = 12;
            _tagline.Foreground = _palette.TextSub;
            _tagline.Margin = new Thickness(0, 5, 0, 0);
            _tagline.Text = Loc.T("Tagline");
            headLeft.Children.Add(_tagline);
            hg.Children.Add(headLeft);

            _fwPill = new Border();
            _fwPill.CornerRadius = new CornerRadius(11);
            _fwPill.Padding = new Thickness(12, 5, 12, 5);
            _fwPill.VerticalAlignment = VerticalAlignment.Center;
            _fwPillText = new TextBlock();
            _fwPillText.FontSize = 11.5;
            _fwPillText.FontWeight = FontWeights.SemiBold;
            _fwPill.Child = _fwPillText;
            _fwPill.DataContext = null;
            Grid.SetColumn(_fwPill, 1);
            hg.Children.Add(_fwPill);

            // ---------------- toolbar ----------------
            Grid toolbar = new Grid();
            toolbar.Margin = new Thickness(0, 12, 0, 0);
            toolbar.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Auto });
            toolbar.RowDefinitions.Add(new RowDefinition() { Height = GridLength.Auto });
            Grid.SetRow(toolbar, 1);
            content.Children.Add(toolbar);

            // row 1: search + action buttons
            Grid row1 = new Grid();
            row1.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            row1.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            Grid.SetRow(row1, 0);
            toolbar.Children.Add(row1);

            Border search = new Border();
            search.CornerRadius = new CornerRadius(_profile.CardRadius);
            search.Background = _palette.SearchBg;
            search.BorderBrush = _palette.CardStroke;
            search.BorderThickness = new Thickness(1);
            search.Height = 38;
            search.Margin = new Thickness(0, 0, 10, 0);
            Grid.SetColumn(search, 0);
            row1.Children.Add(search);

            Grid sg = new Grid();
            sg.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            sg.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            search.Child = sg;

            Path searchIcon = Icons.Make("search", _palette.TextSub, 15);
            searchIcon.Margin = new Thickness(11, 0, 0, 0);
            searchIcon.VerticalAlignment = VerticalAlignment.Center;
            sg.Children.Add(searchIcon);

            Grid searchHost = new Grid();
            searchHost.Margin = new Thickness(8, 0, 8, 0);
            Grid.SetColumn(searchHost, 1);
            sg.Children.Add(searchHost);

            _searchHint = new TextBlock();
            _searchHint.Foreground = _palette.TextSub;
            _searchHint.FontSize = 12.5;
            _searchHint.VerticalAlignment = VerticalAlignment.Center;
            _searchHint.IsHitTestVisible = false;
            searchHost.Children.Add(_searchHint);

            _search = new TextBox();
            _search.Background = Brushes.Transparent;
            _search.BorderThickness = new Thickness(0);
            _search.Foreground = _palette.TextMain;
            _search.FontSize = 12.5;
            _search.VerticalAlignment = VerticalAlignment.Center;
            _search.VerticalContentAlignment = VerticalAlignment.Center;
            _search.CaretBrush = _palette.Accent;
            _search.TextChanged += OnSearchChanged;
            searchHost.Children.Add(_search);

            StackPanel actions = new StackPanel();
            actions.Orientation = Orientation.Horizontal;
            actions.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(actions, 1);
            row1.Children.Add(actions);

            _btnAdd = new IconButton("add", 15, Loc.T("BtnAdd"), null, false);
            _btnAdd.ApplyPalette(_palette);
            _btnAdd.Click += OnAddClick;
            actions.Children.Add(_btnAdd);

            _btnRefresh = new IconButton("refresh", 15, Loc.T("BtnRefresh"), null, false);
            _btnRefresh.ApplyPalette(_palette);
            _btnRefresh.Click += OnRefreshClick;
            _btnRefresh.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_btnRefresh);

            _btnUnblockAll = new IconButton("trash", 15, Loc.T("BtnUnblockAll"), null, false);
            _btnUnblockAll.ApplyPalette(_palette);
            _btnUnblockAll.Click += OnUnblockAllClick;
            _btnUnblockAll.Margin = new Thickness(8, 0, 0, 0);
            actions.Children.Add(_btnUnblockAll);

            // row 2: filter chips
            StackPanel chips = new StackPanel();
            chips.Orientation = Orientation.Horizontal;
            chips.Margin = new Thickness(0, 10, 0, 0);
            Grid.SetRow(chips, 1);
            toolbar.Children.Add(chips);
            _chips.Clear();
            _chips.Add(MakeChip("FilterAll", 0, chips));
            _chips.Add(MakeChip("FilterGames", 1, chips));
            _chips.Add(MakeChip("FilterRunning", 2, chips));
            _chips.Add(MakeChip("FilterBlocked", 3, chips));
            StyleChips();

            // ---------------- banner ----------------
            _banner = new Border();
            _banner.CornerRadius = new CornerRadius(_profile.CardRadius);
            _banner.BorderThickness = new Thickness(1);
            _banner.Padding = new Thickness(12, 8, 12, 8);
            _banner.Margin = new Thickness(0, 10, 0, 0);
            _banner.Visibility = Visibility.Collapsed;
            Grid.SetRow(_banner, 2);
            content.Children.Add(_banner);

            Grid bg = new Grid();
            bg.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            bg.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            _banner.Child = bg;

            Path warnIcon = Icons.Make("warn", _palette.Warn, 16);
            warnIcon.VerticalAlignment = VerticalAlignment.Center;
            warnIcon.Margin = new Thickness(0, 0, 8, 0);
            bg.Children.Add(warnIcon);

            _bannerText = new TextBlock();
            _bannerText.FontSize = 12;
            _bannerText.Foreground = _palette.TextMain;
            _bannerText.VerticalAlignment = VerticalAlignment.Center;
            _bannerText.TextWrapping = TextWrapping.Wrap;
            Grid.SetColumn(_bannerText, 1);
            bg.Children.Add(_bannerText);

            // ---------------- list ----------------
            _list = new ListBox();
            _list.Background = Brushes.Transparent;
            _list.BorderThickness = new Thickness(0);
            _list.SetValue(ScrollViewer.HorizontalScrollBarVisibilityProperty, ScrollBarVisibility.Disabled);
            _list.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
            _list.SetValue(VirtualizingStackPanel.VirtualizationModeProperty, VirtualizationMode.Recycling);
            _list.ItemTemplate = BuildRowTemplate();
            _list.ItemsSource = _visible;

            Style itemStyle = new Style(typeof(ListBoxItem));
            itemStyle.Setters.Add(new Setter(ListBoxItem.BackgroundProperty, Brushes.Transparent));
            itemStyle.Setters.Add(new Setter(ListBoxItem.BorderThicknessProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.PaddingProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.MarginProperty, new Thickness(0)));
            itemStyle.Setters.Add(new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch));
            itemStyle.Setters.Add(new Setter(FocusableProperty, false));
            _list.ItemContainerStyle = itemStyle;
            Grid.SetRow(_list, 3);
            _list.Margin = new Thickness(0, 10, 0, 0);
            content.Children.Add(_list);

            // ---------------- footer ----------------
            Border footer = new Border();
            footer.BorderThickness = new Thickness(0, 1, 0, 0);
            footer.BorderBrush = _palette.CardStroke;
            footer.Padding = new Thickness(18, 8, 18, 10);
            Grid.SetRow(footer, 1);
            body.Children.Add(footer);

            Grid fg = new Grid();
            fg.ColumnDefinitions.Add(new ColumnDefinition() { Width = new GridLength(1, GridUnitType.Star) });
            fg.ColumnDefinitions.Add(new ColumnDefinition() { Width = GridLength.Auto });
            footer.Child = fg;

            _footerLeft = new TextBlock();
            _footerLeft.FontSize = 11.5;
            _footerLeft.Foreground = _palette.TextSub;
            _footerLeft.VerticalAlignment = VerticalAlignment.Center;
            fg.Children.Add(_footerLeft);

            _footerRight = new TextBlock();
            _footerRight.FontSize = 11.5;
            _footerRight.Foreground = _palette.TextSub;
            _footerRight.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(_footerRight, 1);
            fg.Children.Add(_footerRight);
        }

        private Chip MakeChip(string locKey, int kind, Panel parent)
        {
            Chip c = new Chip(Loc.T(locKey), _palette);
            c.Margin = new Thickness(0, 0, 8, 0);
            c.Click += delegate { _filterKind = kind; StyleChips(); ApplyFilter(false); };
            parent.Children.Add(c);
            return c;
        }

        private void StyleChips()
        {
            int i = 0;
            foreach (Chip c in _chips)
            {
                c.SetActive(i == _filterKind, _palette);
                i++;
            }
        }

        private void BuildOverlays()
        {
            // busy overlay
            _busyOverlay = new Border();
            _busyOverlay.Background = new SolidColorBrush(Color.FromArgb(0x66, 0, 0, 0));
            _busyOverlay.Visibility = Visibility.Collapsed;
            _busyOverlay.IsHitTestVisible = true;

            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            sp.VerticalAlignment = VerticalAlignment.Center;
            sp.Orientation = Orientation.Vertical;

            _busyRing = new BusyRing(36, _palette);
            _busyRing.Start();
            _busyRing.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(_busyRing);

            _busyText = new TextBlock();
            _busyText.FontSize = 12.5;
            _busyText.Foreground = _palette.TextMain;
            _busyText.Margin = new Thickness(0, 12, 0, 0);
            _busyText.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(_busyText);

            Border card = new Border();
            card.Background = _palette.CardBg;
            card.BorderBrush = _palette.CardStroke;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(14);
            card.Padding = new Thickness(26, 22, 26, 22);
            card.Child = sp;

            StackPanel host = new StackPanel();
            host.HorizontalAlignment = HorizontalAlignment.Center;
            host.VerticalAlignment = VerticalAlignment.Center;
            host.Children.Add(card);
            _busyOverlay.Child = host;
            _root.Children.Add(_busyOverlay);

            // toasts
            _toasts = new ToastHost();
            _toasts.IsHitTestVisible = false;
            _root.Children.Add(_toasts);

            // confirm modal
            _confirm = new ConfirmModal("", "", _palette, "", "", delegate(bool yes) { });
            _confirm.Visibility = Visibility.Collapsed;
            _root.Children.Add(_confirm);

            // admin gate
            BuildGate();

            ApplyLanguage();
        }

        private void BuildGate()
        {
            _gate = new Border();
            _gate.Background = new SolidColorBrush(Color.FromArgb(0xB0, 8, 10, 14));
            _gate.Visibility = Visibility.Collapsed;

            Border card = new Border();
            card.Background = _palette.CardBg;
            card.BorderBrush = _palette.CardStroke;
            card.BorderThickness = new Thickness(1);
            card.CornerRadius = new CornerRadius(16);
            card.Padding = new Thickness(30, 26, 30, 26);
            card.Width = 480;
            card.HorizontalAlignment = HorizontalAlignment.Center;
            card.VerticalAlignment = VerticalAlignment.Center;

            StackPanel sp = new StackPanel();
            sp.HorizontalAlignment = HorizontalAlignment.Center;

            Path shield = Icons.Make("shield", _palette.Accent, 54);
            shield.HorizontalAlignment = HorizontalAlignment.Center;
            sp.Children.Add(shield);

            TextBlock title = new TextBlock();
            title.Text = Loc.T("WarnNotAdminTitle");
            title.FontSize = 18;
            title.FontWeight = FontWeights.Bold;
            title.Foreground = _palette.TextMain;
            title.HorizontalAlignment = HorizontalAlignment.Center;
            title.Margin = new Thickness(0, 14, 0, 0);
            sp.Children.Add(title);

            TextBlock bodyTxt = new TextBlock();
            bodyTxt.Text = Loc.T("WarnNotAdminBody");
            bodyTxt.FontSize = 12.5;
            bodyTxt.Foreground = _palette.TextSub;
            bodyTxt.TextWrapping = TextWrapping.Wrap;
            bodyTxt.TextAlignment = TextAlignment.Center;
            bodyTxt.Margin = new Thickness(0, 10, 0, 0);
            sp.Children.Add(bodyTxt);

            StackPanel btns = new StackPanel();
            btns.Orientation = Orientation.Horizontal;
            btns.HorizontalAlignment = HorizontalAlignment.Center;
            btns.Margin = new Thickness(0, 20, 0, 0);

            IconButton elevate = new IconButton("admin", 16, Loc.T("BtnElevate"), null, false);
            elevate.ApplyPalette(_palette);
            elevate.Click += OnElevateClick;
            btns.Children.Add(elevate);

            IconButton viewOnly = new IconButton("play", 16, Loc.T("BtnViewOnly"), null, false);
            viewOnly.ApplyPalette(_palette);
            viewOnly.Margin = new Thickness(10, 0, 0, 0);
            viewOnly.Click += OnViewOnlyClick;
            btns.Children.Add(viewOnly);

            sp.Children.Add(btns);
            card.Child = sp;
            _gate.Child = card;
            _root.Children.Add(_gate);
        }

        // =====================================================================
        //  ROW TEMPLATE (icon / name / chips / pill / switch)
        // =====================================================================
        private DataTemplate BuildRowTemplate()
        {
            Converters.NullToCollapsed nullHide = new Converters.NullToCollapsed();
            Converters.NotNullToCollapsed nullShow = new Converters.NotNullToCollapsed();

            FrameworkElementFactory card = new FrameworkElementFactory(typeof(Border), "card");
            card.SetValue(Border.CornerRadiusProperty, new CornerRadius(_profile.CardRadius));
            card.SetValue(Border.BackgroundProperty, _palette.CardBg);
            card.SetValue(Border.BorderBrushProperty, _palette.CardStroke);
            card.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            card.SetValue(Border.PaddingProperty, new Thickness(12, 9, 12, 9));
            card.SetValue(Border.MarginProperty, new Thickness(0, 0, 0, 8));
            card.SetBinding(Border.ToolTipProperty, new Binding("ExePath"));
            card.AddHandler(Border.MouseEnterEvent, new MouseEventHandler(OnRowMouseEnter));
            card.AddHandler(Border.MouseLeaveEvent, new MouseEventHandler(OnRowMouseLeave));
            card.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(OnRowLoaded));

            FrameworkElementFactory grid = new FrameworkElementFactory(typeof(DockPanel));
            grid.SetValue(DockPanel.LastChildFillProperty, true);
            card.AppendChild(grid);

            // icon (real exe icon or placeholder)
            FrameworkElementFactory iconHost = new FrameworkElementFactory(typeof(Grid), "iconHost");
            iconHost.SetValue(Grid.WidthProperty, 34.0);
            iconHost.SetValue(Grid.HeightProperty, 34.0);
            iconHost.SetValue(Grid.VerticalAlignmentProperty, VerticalAlignment.Center);
            iconHost.SetValue(DockPanel.DockProperty, Dock.Left);
            grid.AppendChild(iconHost);

            FrameworkElementFactory img = new FrameworkElementFactory(typeof(Image));
            img.SetValue(Image.WidthProperty, 30.0);
            img.SetValue(Image.HeightProperty, 30.0);
            img.SetValue(Image.VerticalAlignmentProperty, VerticalAlignment.Center);
            img.SetValue(Image.StretchProperty, Stretch.Uniform);
            img.SetBinding(Image.SourceProperty, new Binding("Icon"));
            img.SetBinding(UIElement.VisibilityProperty, new Binding("Icon") { Converter = nullHide });
            iconHost.AppendChild(img);

            FrameworkElementFactory placeholder = new FrameworkElementFactory(typeof(Path));
            placeholder.SetValue(Path.DataProperty, Icons.GeometryOf("app"));
            placeholder.SetValue(Path.StrokeProperty, _palette.TextSub);
            placeholder.SetValue(Path.StrokeThicknessProperty, 1.4);
            placeholder.SetValue(Path.WidthProperty, 24.0);
            placeholder.SetValue(Path.HeightProperty, 24.0);
            placeholder.SetValue(Path.StretchProperty, Stretch.Uniform);
            placeholder.SetValue(Path.VerticalAlignmentProperty, VerticalAlignment.Center);
            placeholder.SetValue(Path.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            placeholder.SetBinding(UIElement.VisibilityProperty, new Binding("Icon") { Converter = nullShow });
            iconHost.AppendChild(placeholder);

            // internet switch (far right - docked first so it takes the edge)
            FrameworkElementFactory sw = new FrameworkElementFactory(typeof(ToggleSwitch));
            sw.SetValue(ToggleSwitch.VerticalAlignmentProperty, VerticalAlignment.Center);
            sw.SetValue(ToggleSwitch.ToolTipProperty, Loc.T("SwitchTooltip"));
            sw.SetValue(DockPanel.DockProperty, Dock.Right);
            sw.SetBinding(ToggleSwitch.IsOnProperty, new Binding("NetOn") { Mode = BindingMode.OneWay });
            sw.SetBinding(ToggleSwitch.IsEnabledProperty, new Binding("ToggleEnabled") { Mode = BindingMode.OneWay });
            sw.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler(OnSwitchClick));
            sw.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(OnSwitchLoaded));
            grid.AppendChild(sw);

            // status pill (right, next to the switch)
            FrameworkElementFactory pill = new FrameworkElementFactory(typeof(Border), "pill");
            pill.SetValue(Border.CornerRadiusProperty, new CornerRadius(10.0));
            pill.SetValue(Border.PaddingProperty, new Thickness(9, 3, 9, 3));
            pill.SetValue(Border.MarginProperty, new Thickness(8, 0, 14, 0));
            pill.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            pill.SetValue(Border.BackgroundProperty, _palette.PillUnknownBg);
            pill.SetValue(DockPanel.DockProperty, Dock.Right);
            grid.AppendChild(pill);

            FrameworkElementFactory pillTxt = new FrameworkElementFactory(typeof(TextBlock), "pillTxt");
            pillTxt.SetValue(TextBlock.FontSizeProperty, 10.5);
            pillTxt.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            pillTxt.SetValue(TextBlock.ForegroundProperty, _palette.PillUnknownFg);
            pillTxt.SetValue(TextBlock.TextProperty, Loc.T("StatusUnknown"));
            pill.AppendChild(pillTxt);

            // text block (fills the rest)
            FrameworkElementFactory text = new FrameworkElementFactory(typeof(StackPanel));
            text.SetValue(StackPanel.MarginProperty, new Thickness(12, 0, 12, 0));
            text.SetValue(StackPanel.VerticalAlignmentProperty, VerticalAlignment.Center);
            grid.AppendChild(text);

            FrameworkElementFactory nameRow = new FrameworkElementFactory(typeof(StackPanel));
            nameRow.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            text.AppendChild(nameRow);

            FrameworkElementFactory name = new FrameworkElementFactory(typeof(TextBlock), "name");
            name.SetValue(TextBlock.TextProperty, new Binding("Name"));
            name.SetValue(TextBlock.FontSizeProperty, 13.5);
            name.SetValue(TextBlock.FontWeightProperty, FontWeights.SemiBold);
            name.SetValue(TextBlock.ForegroundProperty, _palette.TextMain);
            name.SetValue(TextBlock.VerticalAlignmentProperty, VerticalAlignment.Center);
            name.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            nameRow.AppendChild(name);

            FrameworkElementFactory gameChip = new FrameworkElementFactory(typeof(Border), "gameChip");
            gameChip.SetValue(Border.CornerRadiusProperty, new CornerRadius(7.0));
            gameChip.SetValue(Border.BackgroundProperty, _palette.AccentSoft);
            gameChip.SetValue(Border.PaddingProperty, new Thickness(7, 1.5, 7, 1.5));
            gameChip.SetValue(Border.MarginProperty, new Thickness(8, 0, 0, 0));
            gameChip.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            gameChip.SetBinding(UIElement.VisibilityProperty, new Binding("IsGame") { Converter = Booleans.Visible });
            FrameworkElementFactory gameTxt = new FrameworkElementFactory(typeof(TextBlock));
            gameTxt.SetValue(TextBlock.TextProperty, Loc.T("GameTag"));
            gameTxt.SetValue(TextBlock.FontSizeProperty, 9.5);
            gameTxt.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            gameTxt.SetValue(TextBlock.ForegroundProperty, _palette.Accent);
            gameChip.AppendChild(gameTxt);
            nameRow.AppendChild(gameChip);

            FrameworkElementFactory runChip = new FrameworkElementFactory(typeof(Border), "runChip");
            runChip.SetValue(Border.CornerRadiusProperty, new CornerRadius(7.0));
            runChip.SetValue(Border.BackgroundProperty, _palette.ChipBg);
            runChip.SetValue(Border.PaddingProperty, new Thickness(7, 1.5, 7, 1.5));
            runChip.SetValue(Border.MarginProperty, new Thickness(6, 0, 0, 0));
            runChip.SetValue(Border.VerticalAlignmentProperty, VerticalAlignment.Center);
            runChip.SetBinding(UIElement.VisibilityProperty, new Binding("IsRunning") { Converter = Booleans.Visible });
            FrameworkElementFactory runTxt = new FrameworkElementFactory(typeof(TextBlock));
            runTxt.SetValue(TextBlock.TextProperty, Loc.T("RunningTag"));
            runTxt.SetValue(TextBlock.FontSizeProperty, 9.5);
            runTxt.SetValue(TextBlock.FontWeightProperty, FontWeights.Bold);
            runTxt.SetValue(TextBlock.ForegroundProperty, _palette.Ok);
            runChip.AppendChild(runTxt);
            nameRow.AppendChild(runChip);

            FrameworkElementFactory pub = new FrameworkElementFactory(typeof(TextBlock));
            pub.SetValue(TextBlock.TextProperty, new Binding("Publisher"));
            pub.SetValue(TextBlock.FontSizeProperty, 11.0);
            pub.SetValue(TextBlock.ForegroundProperty, _palette.TextSub);
            pub.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            pub.SetValue(TextBlock.MarginProperty, new Thickness(0, 2, 0, 0));
            text.AppendChild(pub);

            DataTemplate tpl = new DataTemplate();
            tpl.VisualTree = card;

            AddStatusTrigger(tpl, AppStatus.Allowed, _palette.PillAllowedBg, _palette.PillAllowedFg, Loc.T("StatusAllowed"));
            AddStatusTrigger(tpl, AppStatus.Blocked, _palette.PillBlockedBg, _palette.PillBlockedFg, Loc.T("StatusBlocked"));
            AddStatusTrigger(tpl, AppStatus.Partial, _palette.PillBlockedBg, _palette.PillBlockedFg, Loc.T("StatusPartial"));
            AddStatusTrigger(tpl, AppStatus.Unknown, _palette.PillUnknownBg, _palette.PillUnknownFg, Loc.T("StatusUnknown"));
            return tpl;
        }

        private static void AddStatusTrigger(DataTemplate tpl, AppStatus status, Brush bg, Brush fg, string label)
        {
            DataTrigger trig = new DataTrigger();
            trig.Binding = new Binding("Status");
            trig.Value = status;
            Setter sBg = new Setter(Border.BackgroundProperty, bg, "pill");
            Setter sFg = new Setter(TextBlock.ForegroundProperty, fg, "pillTxt");
            Setter sTx = new Setter(TextBlock.TextProperty, label, "pillTxt");
            trig.Setters.Add(sBg);
            trig.Setters.Add(sFg);
            trig.Setters.Add(sTx);
            tpl.Triggers.Add(trig);
        }

        // =====================================================================
        //  helpers used by the template (row hover, row load stagger)
        // =====================================================================
        private void OnRowMouseEnter(object sender, MouseEventArgs e)
        {
            Border card = sender as Border;
            if (card == null) return;
            card.BorderBrush = _palette.Accent;
        }

        private void OnRowMouseLeave(object sender, MouseEventArgs e)
        {
            Border card = sender as Border;
            if (card == null) return;
            card.BorderBrush = _palette.CardStroke;
        }

        private void OnRowLoaded(object sender, RoutedEventArgs e)
        {
            Border card = sender as Border;
            if (card == null) return;
            if (!_animateFill) return;
            int delay = _rowLoads * _profile.RowStaggerMs;
            if (delay > 500) delay = 500;
            _rowLoads++;
            TranslateTransform t = new TranslateTransform(0, 14);
            card.RenderTransform = t;
            card.Opacity = 0.0;
            Anim.FadeIn(card, 200, delay);
            Anim.Slide(t, false, 14, 0, 240, delay);
        }

        private void OnSwitchLoaded(object sender, RoutedEventArgs e)
        {
            ToggleSwitch s = sender as ToggleSwitch;
            if (s == null) return;
            s.ApplyPalette(_palette);
        }

        /// <summary>Boolean-to-Visibility helper for template factories.</summary>
        private static class Booleans
        {
            public static readonly Converters.BoolToVisibility Visible = new Converters.BoolToVisibility();
        }
    }

    /// <summary>Pill-shaped filter chip with an active/inactive state.</summary>
    public class Chip : Button
    {
        private readonly Border _shell;
        private readonly TextBlock _label;

        public Chip(string text, Palette palette)
        {
            Cursor = Cursors.Hand;
            Focusable = false;

            _shell = new Border();
            _shell.CornerRadius = new CornerRadius(11);
            _shell.Padding = new Thickness(13, 5, 13, 5);
            _shell.BorderThickness = new Thickness(1);

            _label = new TextBlock();
            _label.Text = text;
            _label.FontSize = 11.5;
            _label.FontWeight = FontWeights.SemiBold;
            _shell.Child = _label;
            Content = _shell;
            SetActive(false, palette);
        }

        public void SetActive(bool active, Palette p)
        {
            _shell.Background = active ? p.AccentSoft : Brushes.Transparent;
            _shell.BorderBrush = active ? p.Accent : p.CardStroke;
            _label.Foreground = active ? p.TextMain : p.TextSub;
        }

        public void SetText(string text)
        {
            _label.Text = text;
        }
    }
}
