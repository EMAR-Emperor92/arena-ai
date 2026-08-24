// ---------------------------------------------------------------------------
// NetGuard - MainWindow.Logic.cs  (Stages 8..17)
// PART 2: window effects hookup + custom resize WndProc, scanning pipeline,
// one-click firewall toggling with rollback, filtering, language & theme.
// ---------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NetGuard.Core;
using NetGuard.Ui;

namespace NetGuard
{
    public partial class MainWindow
    {
        // =====================================================================
        //  SOURCE INITIALIZED: apply the per-Windows backdrop + hook WndProc
        // =====================================================================
        private void OnSourceInit(object sender, EventArgs e)
        {
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            HwndSource src = HwndSource.FromHwnd(hwnd);
            if (src != null) src.AddHook(WndProc);

            switch (_profile.Tier)
            {
                case VisualTier.Glass:
                    if (!Dwm.EnableSheetOfGlass(this))
                    {
                        Background = _palette.WindowBase;
                        Log.Warn("DWM glass unavailable - flat background applied");
                    }
                    break;

                case VisualTier.Acrylic:
                    bool ok = false;
                    if (_os.Build >= 17063) ok = Dwm.EnableAcrylic(this, Dwm.AcrylicTint(_mode == ThemeMode.Dark));
                    if (!ok) ok = Dwm.EnableBlurBehind(this, Dwm.AcrylicTint(_mode == ThemeMode.Dark));
                    if (!ok)
                    {
                        Background = _palette.WindowBase;
                        Log.Warn("Acrylic/blur composition failed - flat background applied");
                    }
                    else if (_mode == ThemeMode.Dark)
                    {
                        Dwm.TryDarkMode(this);
                    }
                    break;

                case VisualTier.Mica:
                    Dwm.EnableRoundedCorners(this);
                    if (_mode == ThemeMode.Dark) Dwm.TryDarkMode(this);
                    if (!Dwm.EnableMica(this))
                    {
                        // 21H2 (22000) has no backdrop attribute - use a flat mica-like tone
                        Background = _palette.WindowBase;
                        Log.Info("Mica attribute not available on build " + _os.Build + " - flat tone applied");
                    }
                    break;
            }
        }

        // =====================================================================
        //  CUSTOM RESIZE + CORRECT MAXIMIZE (kills the classic borderless bugs)
        // =====================================================================
        private const int WM_NCHITTEST = 0x0084;
        private const int WM_GETMINMAXINFO = 0x0024;
        private const int HTCLIENT = 1, HTLEFT = 10, HTRIGHT = 11, HTTOP = 12,
                          HTTOPLEFT = 13, HTTOPRIGHT = 14, HTBOTTOM = 15,
                          HTBOTTOMLEFT = 16, HTBOTTOMRIGHT = 17;

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int x, y; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MINMAXINFO
        {
            public POINT ptReserved, ptMaxSize, ptMaxPosition, ptMinTrackSize, ptMaxTrackSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MONITORINFO
        {
            public int cbSize;
            public RECT rcMonitor, rcWork;
            public int dwFlags;
        }

        [DllImport("user32.dll")]
        private static extern bool GetWindowRect(IntPtr hWnd, out RECT rect);

        [DllImport("user32.dll")]
        private static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);

        [DllImport("user32.dll")]
        private static extern bool GetMonitorInfo(IntPtr hMonitor, ref MONITORINFO info);

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == WM_NCHITTEST)
            {
                if (WindowState == WindowState.Maximized) return IntPtr.Zero; // default client
                RECT r;
                if (!GetWindowRect(hwnd, out r)) return IntPtr.Zero;

                int x = (short)((int)lParam & 0xFFFF);
                int y = (short)(((int)lParam >> 16) & 0xFFFF);

                const int edge = 7, corner = 14;
                bool left = x >= r.Left && x < r.Left + edge;
                bool right = x <= r.Right && x > r.Right - edge;
                bool top = y >= r.Top && y < r.Top + edge;
                bool bottom = y <= r.Bottom && y > r.Bottom - edge;

                int hit;
                if (top && left) hit = HTTOPLEFT;
                else if (top && right) hit = HTTOPRIGHT;
                else if (bottom && left) hit = HTBOTTOMLEFT;
                else if (bottom && right) hit = HTBOTTOMRIGHT;
                else if (left) hit = HTLEFT;
                else if (right) hit = HTRIGHT;
                else if (top) hit = HTTOP;
                else if (bottom) hit = HTBOTTOM;
                else return IntPtr.Zero;

                handled = true;
                return (IntPtr)hit;
            }

            if (msg == WM_GETMINMAXINFO)
            {
                MONITORINFO mi = new MONITORINFO();
                mi.cbSize = Marshal.SizeOf(typeof(MONITORINFO));
                IntPtr mon = MonitorFromWindow(hwnd, 0x2 /*MONITOR_DEFAULTTONEAREST*/);
                if (mon != IntPtr.Zero && GetMonitorInfo(mon, ref mi))
                {
                    MINMAXINFO mmi = (MINMAXINFO)Marshal.PtrToStructure(lParam, typeof(MINMAXINFO));
                    mmi.ptMaxPosition.x = mi.rcWork.Left;
                    mmi.ptMaxPosition.y = mi.rcWork.Top;
                    mmi.ptMaxSize.x = mi.rcWork.Right - mi.rcWork.Left;
                    mmi.ptMaxSize.y = mi.rcWork.Bottom - mi.rcWork.Top;
                    mmi.ptMaxTrackSize.x = mmi.ptMaxSize.x;
                    mmi.ptMaxTrackSize.y = mmi.ptMaxSize.y;
                    mmi.ptMinTrackSize.x = (int)Math.Ceiling(MinWidth);
                    mmi.ptMinTrackSize.y = (int)Math.Ceiling(MinHeight);
                    Marshal.StructureToPtr(mmi, lParam, true);
                    handled = true;
                }
                return IntPtr.Zero;
            }

            return IntPtr.Zero;
        }

        // =====================================================================
        //  READY: entrance animation + first scan + admin gate
        // =====================================================================
        private void OnReady(object sender, EventArgs e)
        {
            ScaleTransform sc = _root.RenderTransform as ScaleTransform;
            if (sc != null) Anim.ScaleTo(sc, 0.97, 1.0, _profile.WindowAnimMs, 0);
            Anim.FadeIn(_root, _profile.WindowAnimMs, 0);

            if (!Admin.IsElevated())
            {
                _viewOnly = true;
                ApplyGlobalSwitchState();
                _gate.Visibility = Visibility.Visible;
                Anim.FadeIn(_gate, 180, 120);
            }
            else
            {
                _gate.Visibility = Visibility.Collapsed;
            }

            Rescan(true);
        }

        private void OnCaptionDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
            {
                ToggleMaximize();
                e.Handled = true;
                return;
            }
            if (e.ButtonState == MouseButtonState.Pressed && Mouse.LeftButton == MouseButtonState.Pressed)
            {
                try { DragMove(); }
                catch (Exception) { /* double-click race - safely ignored */ }
            }
        }

        private void ToggleMaximize()
        {
            if (WindowState == WindowState.Maximized) WindowState = WindowState.Normal;
            else WindowState = WindowState.Maximized;
        }

        protected override void OnStateChanged(EventArgs e)
        {
            base.OnStateChanged(e);
            bool max = WindowState == WindowState.Maximized;
            if (_btnMaxIcon != null && _btnRestoreIcon != null)
            {
                _btnMaxIcon.Visibility = max ? Visibility.Collapsed : Visibility.Visible;
                _btnRestoreIcon.Visibility = max ? Visibility.Visible : Visibility.Collapsed;
            }
        }

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            base.OnClosing(e);
            if (_closingNow) return;

            // persist geometry
            try
            {
                _settings.WindowMaximized = (WindowState == WindowState.Maximized);
                if (WindowState == WindowState.Normal)
                {
                    _settings.WindowWidth = ActualWidth;
                    _settings.WindowHeight = ActualHeight;
                }
                _settings.Language = Loc.Current;
                _settings.Save();
            }
            catch (Exception) { }

            _closingNow = true;
            e.Cancel = true;

            Anim.FadeOut(_root, 130, delegate
            {
                ScaleTransform sc = _root.RenderTransform as ScaleTransform;
                if (sc != null) Anim.ScaleTo(sc, 1.0, 0.97, 120, 0);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    _closingNow = true;
                    Close();
                }), DispatcherPriority.Background, null);
            });
        }

        private void OnWindowKey(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.F && (Keyboard.Modifiers & ModifierKeys.Control) != ModifierKeys.None)
            {
                if (_search != null) { _search.Focus(); _search.SelectAll(); }
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                if (_confirm != null && _confirm.Visibility == Visibility.Visible)
                {
                    _confirm.CloseAnimated();
                    e.Handled = true;
                }
                else if (_search != null && _search.Text.Length > 0)
                {
                    _search.Text = "";
                    e.Handled = true;
                }
            }
        }

        // =====================================================================
        //  LANGUAGE / THEME
        // =====================================================================
        private void OnLangClick(object sender, RoutedEventArgs e)
        {
            _settings.LanguageExplicit = true;
            Loc.Set(Loc.Current == Lang.Fa ? Lang.En : Lang.Fa);   // fires OnLanguageChanged
        }

        private void OnThemeClick(object sender, RoutedEventArgs e)
        {
            _settings.Theme = (_mode == ThemeMode.Dark) ? ThemeKind.Light : ThemeKind.Dark;
            _settings.Save();
            RebuildForTheme();
        }

        private void OnLanguageChanged()
        {
            _settings.Language = Loc.Current;
            _settings.Save();
            ApplyLanguage();
        }

        private void RebuildForTheme()
        {
            _mode = ThemeMgr.Resolve(_settings.Theme);
            _palette = ThemeMgr.Build(_mode, _profile, _accent);
            BuildUi();               // rebuilds the whole tree with the new palette
            if (_busyKey != null) ShowBusyKey(_busyKey, _busyVisible);
            bool showGate = !Admin.IsElevated() && !_gateDismissed;
            _gate.Visibility = showGate ? Visibility.Visible : Visibility.Collapsed;
            Anim.FadeIn(_root, 160, 0);
            ScaleTransform sc = _root.RenderTransform as ScaleTransform;
            if (sc != null) Anim.ScaleTo(sc, 0.985, 1.0, 180, 0);
            ApplyLanguage();
            UpdateBanner();
            UpdateFooter();
        }

        private bool _gateDismissed = false;

        private void ApplyLanguage()
        {
            Title = Loc.T("AppName");
            if (_titleText != null) _titleText.Text = Loc.T("AppName");
            if (_tagline != null) _tagline.Text = Loc.T("Tagline");

            if (_osBadgeText != null)
                _osBadgeText.Text = Loc.T("WindowsBadge", _os.ProductName(), Loc.T(_profile.TierLabelKey()));

            if (_btnLang != null) _btnLang.ToolTip = Loc.T("LangTooltip");
            if (_btnTheme != null) _btnTheme.ToolTip = Loc.T("ThemeTooltip");
            if (_btnMin != null) _btnMin.ToolTip = Loc.T("Minimize");
            if (_btnMax != null) _btnMax.ToolTip = Loc.T("Maximize");
            if (_btnClose != null) _btnClose.ToolTip = Loc.T("Close");

            if (_btnAdd != null) _btnAdd.SetLabel(Loc.T("BtnAdd"));
            if (_btnRefresh != null) _btnRefresh.SetLabel(Loc.T("BtnRefresh"));
            if (_btnUnblockAll != null) _btnUnblockAll.SetLabel(Loc.T("BtnUnblockAll"));

            string[] chipKeys = new string[] { "FilterAll", "FilterGames", "FilterRunning", "FilterBlocked" };
            for (int i = 0; i < _chips.Count && i < chipKeys.Length; i++) _chips[i].SetText(Loc.T(chipKeys[i]));

            if (_searchHint != null && _search != null)
            {
                _searchHint.Text = Loc.T("SearchPlaceholder");
                _searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            }

            if (_busyKey != null && _busyText != null) _busyText.Text = Loc.T(_busyKey);

            // fresh row template with localized pills
            if (_list != null)
            {
                _list.ItemTemplate = BuildRowTemplate();
                RefreshListContainers();
            }

            FlowDirection = Loc.IsRtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            UpdateBanner();
            UpdateFooter();
        }

        private void RefreshListContainers()
        {
            // force containers to re-generate with the new template
            object src = _list.ItemsSource;
            _list.ItemsSource = null;
            _list.ItemsSource = src;
        }

        // =====================================================================
        //  SCAN PIPELINE (Stage 13): never blocks the UI thread
        // =====================================================================
        private void OnRefreshClick(object sender, RoutedEventArgs e)
        {
            Rescan(true);
        }

        private void Rescan(bool animate)
        {
            ShowBusyKey("BusyScanning");
            Task.Factory.StartNew(delegate { return Scanner.Scan(); })
                .ContinueWith(delegate(Task<List<AppEntry>> t) { ScanDone(t, animate); }, _ui);
        }

        private void ScanDone(Task<List<AppEntry>> t, bool animate)
        {
            if (t.Exception != null)
            {
                Log.Error("Scan failed", t.Exception.GetBaseException());
                HideBusy();
                Toast(Loc.T("ToastNoApps"), true);
                return;
            }

            List<AppEntry> apps = t.Result;
            _all.Clear();
            foreach (AppEntry a in apps) _all.Add(new AppEntryVm(a));
            ApplyGlobalSwitchState();

            if (apps.Count == 0)
            {
                HideBusy();
                Toast(Loc.T("ToastNoApps"), true);
                ApplyFilter(false);
                return;
            }

            // statuses come from the firewall in a second hop
            Task.Factory.StartNew(delegate { return Firewall.ScanBlockedPaths(); })
                .ContinueWith(delegate(Task<Dictionary<string, PathStatus>> t2) { StatusesDone(t2, animate); }, _ui);
        }

        private void StatusesDone(Task<Dictionary<string, PathStatus>> t, bool animate)
        {
            if (t.Exception != null)
            {
                Log.Error("Status scan failed", t.Exception.GetBaseException());
                _fwAvailable = false;
            }
            else
            {
                Dictionary<string, PathStatus> map = t.Result;
                foreach (AppEntryVm vm in _all)
                {
                    PathStatus st;
                    if (map.TryGetValue(vm.ExePath, out st))
                    {
                        vm.Status = st.State == PathState.Blocked ? AppStatus.Blocked
                                  : st.State == PathState.Partial ? AppStatus.Partial
                                  : AppStatus.Allowed;
                    }
                    else
                    {
                        vm.Status = _fwAvailable ? AppStatus.Allowed : AppStatus.Unknown;
                    }
                }
            }

            _fwAvailable = Firewall.IsAvailable();
            Task.Factory.StartNew(delegate { return Firewall.FirewallEnabled(); })
                .ContinueWith(delegate(Task<bool?> t3)
                {
                    if (t3.Exception == null) _fwEnabled = t3.Result;
                    UpdateFwPill();
                    HideBusy();
                    ApplyFilter(animate);
                    if (!animate) Toast(Loc.T("ToastRefreshed"), false);
                }, _ui);
        }

        /// <summary>Re-read firewall states after a toggle without rescanning apps.</summary>
        private void RefreshStatuses()
        {
            Task.Factory.StartNew(delegate { return Firewall.ScanBlockedPaths(); })
                .ContinueWith(delegate(Task<Dictionary<string, PathStatus>> t)
                {
                    if (t.Exception != null)
                    {
                        Log.Error("RefreshStatuses failed", t.Exception.GetBaseException());
                        return;
                    }
                    Dictionary<string, PathStatus> map = t.Result;
                    foreach (AppEntryVm vm in _all)
                    {
                        PathStatus st;
                        if (map.TryGetValue(vm.ExePath, out st))
                        {
                            vm.Status = st.State == PathState.Blocked ? AppStatus.Blocked
                                      : st.State == PathState.Partial ? AppStatus.Partial
                                      : AppStatus.Allowed;
                        }
                        else vm.Status = _fwAvailable ? AppStatus.Allowed : AppStatus.Unknown;
                    }
                    UpdateFooter();
                }, _ui);
        }

        // =====================================================================
        //  THE ONE-CLICK SWITCH (Stage 10): per-app internet cut / restore
        // =====================================================================
        private void OnSwitchClick(object sender, RoutedEventArgs e)
        {
            ToggleSwitch sw = sender as ToggleSwitch;
            if (sw == null) return;
            AppEntryVm vm = sw.DataContext as AppEntryVm;
            if (vm == null) return;

            if (_viewOnly || vm.IsBusy)
            {
                // never double-fire, never act in view-only mode
                e.Handled = true;
                return;
            }

            string path = vm.ExePath;
            string name = vm.Name;
            bool blockIt = vm.NetOn;   // currently connected -> user wants it cut

            vm.IsBusy = true;

            Task.Factory.StartNew(delegate { return Firewall.SetInternetBlocked(path, blockIt); })
                .ContinueWith(delegate(Task<FwResult> t)
                {
                    FwResult result;
                    if (t.Exception != null)
                    {
                        Log.Error("Toggle failed for " + path, t.Exception.GetBaseException());
                        result = FwResult.Error;
                    }
                    else
                    {
                        result = t.Result;
                    }
                    vm.IsBusy = false;

                    if (result == FwResult.Ok)
                    {
                        vm.Status = blockIt ? AppStatus.Blocked : AppStatus.Allowed;
                        Toast(string.Format(System.Globalization.CultureInfo.CurrentCulture,
                              Loc.T(blockIt ? "ToastBlockOk" : "ToastUnblockOk"), name), false);
                        RefreshStatuses();
                    }
                    else if (result == FwResult.Denied)
                    {
                        Toast(string.Format(System.Globalization.CultureInfo.CurrentCulture,
                              Loc.T(blockIt ? "ToastBlockFail" : "ToastUnblockFail"), name), true);
                        if (!_viewOnly && !Admin.IsElevated()) ShowGateAgain();
                    }
                    else
                    {
                        Toast(string.Format(System.Globalization.CultureInfo.CurrentCulture,
                              Loc.T(blockIt ? "ToastBlockFail" : "ToastUnblockFail"), name), true);
                    }
                }, _ui);
        }

        private void ShowGateAgain()
        {
            if (_gate.Visibility != Visibility.Visible)
            {
                _gate.Visibility = Visibility.Visible;
                Anim.FadeIn(_gate, 160, 0);
            }
        }

        private void OnElevateClick(object sender, RoutedEventArgs e)
        {
            if (Admin.TryElevateRestart())
            {
                _closingNow = true;   // skip the exit animation, just go
                Close();
            }
            else
            {
                Toast(Loc.T("ElevateCancelled"), true);
            }
        }

        private void OnViewOnlyClick(object sender, RoutedEventArgs e)
        {
            _viewOnly = true;
            _gateDismissed = true;
            ApplyGlobalSwitchState();
            Anim.FadeOut(_gate, 160, delegate { _gate.Visibility = Visibility.Collapsed; });
            UpdateBanner();
        }

        private void ApplyGlobalSwitchState()
        {
            bool enabled = !_viewOnly;
            foreach (AppEntryVm vm in _all) vm.SetGlobalEnabled(enabled);
        }

        // =====================================================================
        //  FILTERS & SEARCH
        // =====================================================================
        private void OnSearchChanged(object sender, TextChangedEventArgs e)
        {
            if (_searchHint != null)
                _searchHint.Visibility = _search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

            if (_searchDebounce == null)
            {
                _searchDebounce = new DispatcherTimer();
                _searchDebounce.Interval = TimeSpan.FromMilliseconds(220);
                _searchDebounce.Tick += delegate
                {
                    _searchDebounce.Stop();
                    ApplyFilter(false);
                };
            }
            _searchDebounce.Stop();
            _searchDebounce.Start();
        }

        private bool MatchesFilter(AppEntryVm vm)
        {
            if (!string.IsNullOrEmpty(_filterText))
            {
                string needle = _filterText.ToLowerInvariant();
                if (vm.Name == null ||
                    (vm.Name.ToLowerInvariant().IndexOf(needle, StringComparison.Ordinal) < 0 &&
                     vm.ExePath.ToLowerInvariant().IndexOf(needle, StringComparison.Ordinal) < 0))
                {
                    return false;
                }
            }
            switch (_filterKind)
            {
                case 1: return vm.IsGame;
                case 2: return vm.IsRunning;
                case 3: return vm.Status == AppStatus.Blocked || vm.Status == AppStatus.Partial;
                default: return true;
            }
        }

        private void ApplyFilter(bool animate)
        {
            _filterText = _search != null ? _search.Text : "";
            _visible = new ObservableCollection<AppEntryVm>();
            foreach (AppEntryVm vm in _all)
            {
                if (MatchesFilter(vm)) _visible.Add(vm);
            }
            _list.ItemsSource = _visible;
            _animateFill = animate;
            _rowLoads = 0;
            if (!animate)
            {
                if (_visible.Count == 0 && _all.Count > 0) Toast(Loc.T("ToastNoResult"), false);
            }
            // stop staggering new containers shortly after the fill
            DispatcherTimer stop = new DispatcherTimer();
            stop.Interval = TimeSpan.FromMilliseconds(1400);
            stop.Tick += delegate { stop.Stop(); _animateFill = false; };
            stop.Start();

            UpdateFooter();
        }

        // =====================================================================
        //  ADD / UNBLOCK-ALL
        // =====================================================================
        private void OnAddClick(object sender, RoutedEventArgs e)
        {
            Microsoft.Win32.OpenFileDialog dlg = new Microsoft.Win32.OpenFileDialog();
            dlg.Title = Loc.T("AddDialogTitle");
            dlg.Filter = "Program (*.exe)|*.exe";
            dlg.CheckFileExists = true;
            bool? ok = dlg.ShowDialog(this);
            if (ok != true) return;

            string path = dlg.FileName;
            foreach (AppEntryVm existing in _all)
            {
                if (string.Equals(existing.ExePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    Toast(Loc.T("ToastAddExists"), false);
                    return;
                }
            }

            AppEntry entry = Scanner.MakeManualEntry(path);
            if (entry == null)
            {
                Toast(Loc.T("ToastAddExists"), true);
                return;
            }
            AppEntryVm vm = new AppEntryVm(entry);
            vm.SetGlobalEnabled(!_viewOnly);
            _all.Add(vm);
            Toast(string.Format(System.Globalization.CultureInfo.CurrentCulture, Loc.T("ToastAdded"), entry.Name), false);
            ApplyFilter(false);
            RefreshStatuses();
        }

        private void OnUnblockAllClick(object sender, RoutedEventArgs e)
        {
            if (_viewOnly || _all.Count == 0) { ShowGateAgain(); return; }
            ConfirmModal modal = new ConfirmModal(
                Loc.T("ConfirmTitle"), Loc.T("ConfirmUnblockAll"), _palette,
                Loc.T("Yes"), Loc.T("No"), delegate(bool yes)
                {
                    if (!yes) return;
                    ShowBusyKey("BusyApplying");
                    Task.Factory.StartNew(delegate { return Firewall.RemoveAllNetGuardRules(); })
                        .ContinueWith(delegate(Task<FwResult> t)
                        {
                            HideBusy();
                            if (t.Exception != null)
                            {
                                Log.Error("UnblockAll failed", t.Exception.GetBaseException());
                            }
                            Toast(Loc.T("ToastUnblockAllOk"), t.Result != FwResult.Ok);
                            RefreshStatuses();
                        }, _ui);
                });
            _root.Children.Remove(_confirm);
            _confirm = modal;
            _root.Children.Add(_confirm);
            modal.Open();
        }

        // =====================================================================
        //  BANNERS / FOOTER / BUSY / TOAST
        // =====================================================================
        private string _busyKey;
        private bool _busyVisible;

        private void ShowBusyKey(string key)
        {
            _busyKey = key;
            _busyVisible = true;
            if (_busyOverlay == null) return;
            _busyText.Text = Loc.T(key);
            _busyOverlay.Visibility = Visibility.Visible;
            _busyOverlay.Opacity = 0;
            Anim.FadeIn(_busyOverlay, 150, 0);
        }

        private void HideBusy()
        {
            _busyVisible = false;
            if (_busyOverlay == null) return;
            Anim.FadeOut(_busyOverlay, 140, delegate { _busyOverlay.Visibility = Visibility.Collapsed; });
        }

        private void Toast(string message, bool danger)
        {
            if (_toasts != null) _toasts.Show(message, _palette, danger);
        }

        private void UpdateFwPill()
        {
            if (_fwPillText == null) return;
            bool off = (_fwEnabled == false) || !_fwAvailable;
            _fwPill.Background = off ? _palette.PillBlockedBg : _palette.PillAllowedBg;
            _fwPillText.Foreground = off ? _palette.PillBlockedFg : _palette.PillAllowedFg;
            _fwPillText.Text = _fwAvailable
                ? (_fwEnabled == false ? Loc.T("FirewallOff") : Loc.T("FirewallOn"))
                : Loc.T("StatusUnknown");
            UpdateBanner();
        }

        private void UpdateBanner()
        {
            if (_banner == null || _bannerText == null) return;

            if (!_fwAvailable)
            {
                _banner.Background = _palette.PillBlockedBg;
                _banner.BorderBrush = _palette.Danger;
                _bannerText.Text = Loc.T("FirewallOff");
                _banner.Visibility = Visibility.Visible;
            }
            else if (_fwEnabled == false)
            {
                _banner.Background = _palette.PillBlockedBg;
                _banner.BorderBrush = _palette.Danger;
                _bannerText.Text = Loc.T("FirewallOff");
                _banner.Visibility = Visibility.Visible;
            }
            else if (_viewOnly)
            {
                _banner.Background = _palette.AccentSoft;
                _banner.BorderBrush = _palette.Accent;
                _bannerText.Text = Loc.T("ViewOnlyMode") + "  -  " + Loc.T("NeedsNetNote");
                _banner.Visibility = Visibility.Visible;
            }
            else
            {
                _banner.Visibility = Visibility.Collapsed;
            }
        }

        private void UpdateFooter()
        {
            if (_footerLeft == null || _footerRight == null) return;
            int blocked = 0;
            foreach (AppEntryVm vm in _all)
            {
                if (vm.Status == AppStatus.Blocked || vm.Status == AppStatus.Partial) blocked++;
            }
            _footerLeft.Text = string.Format(System.Globalization.CultureInfo.CurrentCulture,
                Loc.T("FooterInfo"), Loc.Num(_visible.Count), Loc.Num(blocked));
            string right = "NetGuard 1.0";
            if (_viewOnly) right += "  |  " + Loc.T("FooterViewOnly");
            _footerRight.Text = right;
        }
    }
}
