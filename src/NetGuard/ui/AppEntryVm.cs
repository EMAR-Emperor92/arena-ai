// ---------------------------------------------------------------------------
// NetGuard - AppEntryVm.cs
// Row view-model + value converters used by the DataTemplate.
// INotifyPropertyChanged keeps the pill / switch / busy state live.
// ---------------------------------------------------------------------------

using System;
using System.ComponentModel;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using NetGuard.Core;

namespace NetGuard.Ui
{
    public enum AppStatus { Allowed, Blocked, Partial, Unknown }

    public sealed class AppEntryVm : INotifyPropertyChanged
    {
        public AppEntry Data;

        private AppStatus _status = AppStatus.Unknown;
        private bool _busy;
        private bool _globallyEnabled = true;

        public AppEntryVm(AppEntry data) { Data = data; }

        public event PropertyChangedEventHandler PropertyChanged;

        private void Raise(string prop)
        {
            PropertyChangedEventHandler h = PropertyChanged;
            if (h != null) h(this, new PropertyChangedEventArgs(prop));
        }

        public string Name      { get { return Data.Name; } }
        public string ExePath   { get { return Data.ExePath; } }
        public string Publisher { get { return Data.Publisher; } }
        public bool IsGame      { get { return Data.IsGame; } }
        public bool IsRunning   { get { return Data.IsRunning; } }
        public ImageSource Icon { get { return Data.Icon; } }

        public AppStatus Status
        {
            get { return _status; }
            set { if (_status != value) { _status = value; Raise("Status"); Raise("NetOn"); } }
        }

        public bool NetOn
        {
            get { return _status == AppStatus.Allowed; }
        }

        public bool IsBusy
        {
            get { return _busy; }
            set { if (_busy != value) { _busy = value; Raise("IsBusy"); Raise("ToggleEnabled"); } }
        }

        public bool ToggleEnabled
        {
            get { return !_busy && _globallyEnabled; }
        }

        /// <summary>View-only mode: every switch disabled at once.</summary>
        public void SetGlobalEnabled(bool enabled)
        {
            if (_globallyEnabled == enabled) return;
            _globallyEnabled = enabled;
            Raise("ToggleEnabled");
        }
    }
}

namespace NetGuard.Ui.Converters
{
    /// <summary>null -> Collapsed, value -> Visible (for the exe icon).</summary>
    public sealed class NullToCollapsed : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value == null ? Visibility.Collapsed : Visibility.Visible;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>null -> Visible, value -> Collapsed (for the placeholder icon).</summary>
    public sealed class NotNullToCollapsed : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return value == null ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }

    /// <summary>true -> Visible, false -> Collapsed (chips in the row template).</summary>
    public sealed class BoolToVisibility : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            bool b = value is bool && (bool)value;
            return b ? Visibility.Visible : Visibility.Collapsed;
        }
        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            throw new NotSupportedException();
        }
    }
}
