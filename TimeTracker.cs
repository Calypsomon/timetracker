// TimeTracker – simple activity time tracker with GitHub-style heatmaps.
// Build with build.cmd (uses the C# compiler that ships with Windows / .NET Framework 4.x).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace TimeTracker
{
    // ------------------------------------------------------------------ data

    public class Activity
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Color { get; set; }
        public Dictionary<string, long> Days { get; set; } // "yyyy-MM-dd" -> seconds
        public Activity() { Days = new Dictionary<string, long>(); }
    }

    public class Data
    {
        public List<Activity> Activities { get; set; }
        public Data() { Activities = new List<Activity>(); }
    }

    static class Store
    {
        public static string FilePath = System.IO.Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TimeTracker", "data.json");

        public static Data Load()
        {
            if (!File.Exists(FilePath)) return new Data();
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Data>(File.ReadAllText(FilePath));
                if (d == null || d.Activities == null) d = new Data();
                foreach (var a in d.Activities) if (a.Days == null) a.Days = new Dictionary<string, long>();
                return d;
            }
            catch
            {
                // keep the unreadable file instead of overwriting it
                File.Copy(FilePath, FilePath + ".defekt-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"), true);
                return new Data();
            }
        }

        public static void Save(Data d)
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(FilePath));
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, new JavaScriptSerializer().Serialize(d));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
        }
    }

    static class Days
    {
        public static string Key(DateTime d) { return d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }

        public static long Get(Activity a, DateTime d)
        {
            long v;
            return a.Days.TryGetValue(Key(d), out v) ? v : 0;
        }

        public static void Add(Activity a, DateTime d, long seconds) { a.Days[Key(d)] = Get(a, d) + seconds; }

        public static long SumSince(Activity a, DateTime from)
        {
            string k = Key(from);
            return a.Days.Where(kv => string.CompareOrdinal(kv.Key, k) >= 0).Sum(kv => kv.Value);
        }

        // first Monday of the 53-week grid that ends with the current week
        public static DateTime GridStart()
        {
            DateTime today = DateTime.Today;
            int dow = ((int)today.DayOfWeek + 6) % 7; // Monday = 0
            return today.AddDays(-dow - 7 * 52);
        }
    }

    static class Fmt
    {
        public static readonly CultureInfo De = new CultureInfo("de-DE");

        public static string Duration(long s)
        {
            long h = s / 3600, m = (s % 3600) / 60;
            if (h > 0) return m > 0 ? h + " Std. " + m + " Min." : h + " Std.";
            if (m > 0) return m + " Min.";
            return s > 0 ? s + " Sek." : "0 Min.";
        }

        public static string Clock(TimeSpan t)
        {
            if (t < TimeSpan.Zero) t = TimeSpan.Zero;
            return string.Format("{0:00}:{1:00}:{2:00}", (int)t.TotalHours, t.Minutes, t.Seconds);
        }
    }

    // ----------------------------------------------------------------- theme

    static class Theme
    {
        public static Color Hex(string h) { return (Color)ColorConverter.ConvertFromString(h); }

        public static SolidColorBrush B(string h) { var b = new SolidColorBrush(Hex(h)); b.Freeze(); return b; }
        public static SolidColorBrush B(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }

        public static readonly SolidColorBrush Bg = B("#0d1117");
        public static readonly SolidColorBrush Border = B("#30363d");
        public static readonly SolidColorBrush Text = B("#e6edf3");
        public static readonly SolidColorBrush Muted = B("#9198a1");
        public static readonly SolidColorBrush Track = B("#21262d");
        public static readonly Color Empty = Hex("#161b22");

        public static readonly string[] Palette =
            { "#39d353", "#58a6ff", "#bc8cff", "#ff7b72", "#ffa657", "#e3b341", "#39c5cf", "#f778ba" };

        public static readonly Color[] Greens =
            { Empty, Hex("#0e4429"), Hex("#006d32"), Hex("#26a641"), Hex("#39d353") };

        public static Color Mix(Color a, Color b, double t)
        {
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
        }

        public static Color[] LevelsFor(Color c)
        {
            return new[] { Empty, Mix(Empty, c, 0.3), Mix(Empty, c, 0.5), Mix(Empty, c, 0.75), c };
        }

        public static int Level(long seconds)
        {
            double h = seconds / 3600.0;
            if (seconds <= 0) return 0;
            if (h < 1) return 1;
            if (h < 3) return 2;
            if (h < 6) return 3;
            return 4;
        }

        public const string Styles = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style TargetType='Button'>
    <Setter Property='Foreground' Value='#e6edf3'/>
    <Setter Property='Background' Value='#21262d'/>
    <Setter Property='BorderBrush' Value='#3d444d'/>
    <Setter Property='Padding' Value='14,6'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='Button'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='6' Padding='{TemplateBinding Padding}'>
            <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.85'/></Trigger>
            <Trigger Property='IsPressed' Value='True'><Setter TargetName='b' Property='Opacity' Value='0.7'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='TextBox'>
    <Setter Property='Foreground' Value='#e6edf3'/>
    <Setter Property='Background' Value='#0d1117'/>
    <Setter Property='BorderBrush' Value='#3d444d'/>
    <Setter Property='CaretBrush' Value='#e6edf3'/>
    <Setter Property='Padding' Value='8,0'/>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='TextBox'>
          <Border x:Name='b' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
                  BorderThickness='1' CornerRadius='6'>
            <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' VerticalAlignment='Center'/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='b' Property='BorderBrush' Value='#1f6feb'/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ToolTip'>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ToolTip'>
          <Border Background='#3d444d' CornerRadius='6' Padding='8,4' Margin='0,0,0,4'>
            <ContentPresenter TextElement.Foreground='#ffffff' TextElement.FontSize='12'/>
          </Border>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
  <Style TargetType='ScrollBar'>
    <Setter Property='Width' Value='10'/>
    <Setter Property='Template'>
      <Setter.Value>
        <ControlTemplate TargetType='ScrollBar'>
          <Track x:Name='PART_Track' IsDirectionReversed='True' Orientation='{TemplateBinding Orientation}'>
            <Track.Thumb>
              <Thumb>
                <Thumb.Template>
                  <ControlTemplate TargetType='Thumb'><Border Background='#30363d' CornerRadius='4' Margin='2'/></ControlTemplate>
                </Thumb.Template>
              </Thumb>
            </Track.Thumb>
          </Track>
        </ControlTemplate>
      </Setter.Value>
    </Setter>
  </Style>
</ResourceDictionary>";
    }

    static class Native
    {
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);

        public static void ClickThrough(IntPtr h)
        {
            const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            SetWindowLong(h, GWL_EXSTYLE, GetWindowLong(h, GWL_EXSTYLE) | WS_EX_TRANSPARENT | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE);
        }

        public static void DarkTitleBar(IntPtr h)
        {
            try
            {
                int on = 1; DwmSetWindowAttribute(h, 20, ref on, 4);          // immersive dark mode
                int caption = 0x0017110d; DwmSetWindowAttribute(h, 35, ref caption, 4); // caption = #0d1117
            }
            catch { }
        }
    }

    // --------------------------------------------------------------- heatmap

    class Heatmap
    {
        static readonly string[] Months = { "Jan", "Feb", "Mär", "Apr", "Mai", "Jun", "Jul", "Aug", "Sep", "Okt", "Nov", "Dez" };
        static readonly string[] DayLabels = { "Mo", "", "Mi", "", "Fr", "", "" };

        public readonly Canvas Root;
        readonly Dictionary<DateTime, Rectangle> cells = new Dictionary<DateTime, Rectangle>();
        readonly SolidColorBrush[] brushes;
        readonly Func<DateTime, long> secondsFor;

        public Heatmap(double size, double gap, Color[] levels, Func<DateTime, long> secondsFor)
        {
            this.secondsFor = secondsFor;
            brushes = levels.Select(c => Theme.B(c)).ToArray();
            var outline = Theme.B(Color.FromArgb(14, 255, 255, 255));

            const double labelW = 30, labelH = 18;
            double step = size + gap;
            DateTime today = DateTime.Today, start = Days.GridStart();
            Root = new Canvas { Width = labelW + 53 * step - gap, Height = labelH + 7 * step - gap };

            for (int r = 0; r < 7; r++)
            {
                if (DayLabels[r] == "") continue;
                var t = new TextBlock { Text = DayLabels[r], FontSize = 10, Foreground = Theme.Muted };
                Canvas.SetLeft(t, 0); Canvas.SetTop(t, labelH + r * step + size / 2 - 7);
                Root.Children.Add(t);
            }

            double lastLabelX = double.MinValue;
            for (int c = 0; c < 53; c++)
            {
                DateTime col = start.AddDays(7 * c);
                double x = labelW + c * step;

                int month = -1;
                for (int r = 0; r < 7; r++) if (col.AddDays(r).Day == 1) { month = col.AddDays(r).Month - 1; break; }
                if (month < 0 && c == 0 && (new DateTime(col.Year, col.Month, 1).AddMonths(1) - col).TotalDays >= 21)
                    month = col.Month - 1;
                if (month >= 0 && x - lastLabelX >= 3 * step)
                {
                    var t = new TextBlock { Text = Months[month], FontSize = 11, Foreground = Theme.Text };
                    Canvas.SetLeft(t, x); Canvas.SetTop(t, 0);
                    Root.Children.Add(t);
                    lastLabelX = x;
                }

                for (int r = 0; r < 7; r++)
                {
                    DateTime d = col.AddDays(r);
                    if (d > today) break;
                    var rect = new Rectangle { Width = size, Height = size, RadiusX = 2, RadiusY = 2, Stroke = outline, StrokeThickness = 1 };
                    ToolTipService.SetInitialShowDelay(rect, 0);
                    ToolTipService.SetBetweenShowDelay(rect, 0);
                    ToolTipService.SetPlacement(rect, PlacementMode.Top);
                    Canvas.SetLeft(rect, x); Canvas.SetTop(rect, labelH + r * step);
                    Root.Children.Add(rect);
                    cells[d] = rect;
                }
            }
            Refresh();
        }

        public void Refresh()
        {
            foreach (var kv in cells)
            {
                long s = secondsFor(kv.Key);
                var rect = kv.Value;
                if (rect.Tag is long && (long)rect.Tag == s) continue;
                rect.Tag = s;
                rect.Fill = brushes[Theme.Level(s)];
                rect.ToolTip = (s > 0 ? Fmt.Duration(s) : "Keine Zeit") + " am " + kv.Key.ToString("dddd, d. MMMM yyyy", Fmt.De);
            }
        }

        public static FrameworkElement Legend(Color[] levels, double size, double width)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            sp.Children.Add(new TextBlock { Text = "Weniger", FontSize = 11, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 6, 0), VerticalAlignment = VerticalAlignment.Center });
            foreach (var c in levels)
                sp.Children.Add(new Rectangle { Width = size, Height = size, RadiusX = 2, RadiusY = 2, Fill = Theme.B(c), Margin = new Thickness(0, 0, 3, 0), VerticalAlignment = VerticalAlignment.Center });
            sp.Children.Add(new TextBlock { Text = "Mehr", FontSize = 11, Foreground = Theme.Muted, Margin = new Thickness(3, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center });
            return new Grid { Width = width, Margin = new Thickness(0, 8, 0, 0), Children = { sp } };
        }
    }

    // --------------------------------------------------------------- overlay

    class Overlay : Window
    {
        readonly TextBlock time;
        readonly double right;

        public Overlay(string name, Color color, double right, double top)
        {
            this.right = right;
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            Topmost = true; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
            ResizeMode = ResizeMode.NoResize; SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.Manual; Left = right - 180; Top = top;

            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            sp.Children.Add(new Ellipse { Width = 8, Height = 8, Fill = Theme.B(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            sp.Children.Add(new TextBlock { Text = name, Foreground = Theme.Text, FontWeight = FontWeights.SemiBold, FontSize = 12, MaxWidth = 220, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            time = new TextBlock { Text = "00:00:00", FontFamily = new FontFamily("Consolas"), FontSize = 12, Foreground = Theme.Muted, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(time);
            Content = new Border
            {
                Child = sp, Background = Theme.B(Color.FromArgb(235, 22, 27, 34)), BorderBrush = Theme.Border,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 5, 10, 5)
            };
            FontFamily = new FontFamily("Segoe UI");
            SizeChanged += (s, e) => Left = this.right - ActualWidth;
            SourceInitialized += (s, e) => Native.ClickThrough(new WindowInteropHelper(this).Handle);
        }

        public void SetTime(string t) { time.Text = t; }
    }

    // ----------------------------------------------------------- main window

    class Card
    {
        public Activity A;
        public Heatmap Map;
        public Border Box;
        public Button Btn;
        public TextBlock Timer, Today, Year;
    }

    public class MainWindow : Window
    {
        readonly Data data;
        readonly StackPanel list = new StackPanel { Margin = new Thickness(24, 16, 24, 24) };
        readonly Dictionary<string, Card> cards = new Dictionary<string, Card>();
        readonly List<Overlay> overlays = new List<Overlay>();
        readonly DispatcherTimer timer;
        Heatmap totalMap;
        TextBlock totalYear;
        StackPanel weekPanel;
        TextBox nameBox;
        WrapPanel swatches;
        string selectedColor;
        DateTime builtFor;

        Activity running;
        DateTime segStart, sessionStart, suspendAt;
        bool suspended;
        int ticks;

        public MainWindow()
        {
            data = Store.Load();
            Title = "TimeTracker";
            Width = 1200; Height = 880; MinWidth = 1000; MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Bg; Foreground = Theme.Text; FontFamily = new FontFamily("Segoe UI");

            var root = new DockPanel();
            var header = BuildHeader();
            DockPanel.SetDock(header, Dock.Top);
            root.Children.Add(header);
            root.Children.Add(new ScrollViewer { Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
            Content = root;

            PickNextColor();
            BuildList();

            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += Tick;
            timer.Start();

            SourceInitialized += (s, e) => Native.DarkTitleBar(new WindowInteropHelper(this).Handle);
            Closing += (s, e) => StopTracking();
            SystemEvents.PowerModeChanged += OnPowerModeChanged;
            Closed += (s, e) => SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        }

        // ---- header with "add activity" form

        FrameworkElement BuildHeader()
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            grid.Children.Add(new TextBlock { Text = "Zeiterfassung", FontSize = 20, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });

            var form = new StackPanel { Orientation = Orientation.Horizontal };
            Grid.SetColumn(form, 1);

            nameBox = new TextBox { Width = 240, Height = 32 };
            var placeholder = new TextBlock { Text = "Neue Aktivität …", Foreground = Theme.Muted, FontSize = 13, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            nameBox.TextChanged += (s, e) => placeholder.Visibility = nameBox.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            nameBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) AddActivity(); };
            form.Children.Add(new Grid { Children = { nameBox, placeholder } });

            swatches = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
            foreach (var hex in Theme.Palette)
            {
                var sw = new Border { Width = 20, Height = 20, CornerRadius = new CornerRadius(10), Background = Theme.B(hex), BorderThickness = new Thickness(2), Margin = new Thickness(2, 0, 2, 0), Cursor = Cursors.Hand, Tag = hex };
                sw.MouseLeftButtonUp += (s, e) => { selectedColor = (string)((Border)s).Tag; UpdateSwatches(); };
                swatches.Children.Add(sw);
            }
            form.Children.Add(swatches);

            var add = new Button { Content = "+ Hinzufügen", Height = 32, Background = Theme.B("#238636"), BorderBrush = Theme.B("#2ea043") };
            add.Click += (s, e) => AddActivity();
            form.Children.Add(add);
            grid.Children.Add(form);

            return new Border { Child = grid, Padding = new Thickness(24, 14, 24, 14), BorderBrush = Theme.Border, BorderThickness = new Thickness(0, 0, 0, 1), Background = Theme.B("#010409") };
        }

        void UpdateSwatches()
        {
            foreach (Border sw in swatches.Children)
                sw.BorderBrush = (string)sw.Tag == selectedColor ? Brushes.White : Brushes.Transparent;
        }

        void PickNextColor()
        {
            selectedColor = Theme.Palette.FirstOrDefault(p => data.Activities.All(a => !string.Equals(a.Color, p, StringComparison.OrdinalIgnoreCase)))
                            ?? Theme.Palette[data.Activities.Count % Theme.Palette.Length];
            UpdateSwatches();
        }

        void AddActivity()
        {
            string name = nameBox.Text.Trim();
            if (name.Length == 0) { nameBox.Focus(); return; }
            data.Activities.Add(new Activity { Id = Guid.NewGuid().ToString("N"), Name = name, Color = selectedColor });
            Save();
            nameBox.Text = "";
            PickNextColor();
            BuildList();
        }

        void DeleteActivity(Activity a)
        {
            var res = MessageBox.Show(this, "Aktivität \"" + a.Name + "\" mit allen erfassten Zeiten löschen?", "Löschen",
                                      MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (res != MessageBoxResult.Yes) return;
            if (running == a) StopTracking();
            data.Activities.Remove(a);
            Save();
            PickNextColor();
            BuildList();
        }

        // ---- list

        static Border Panel(Thickness padding)
        {
            return new Border { BorderBrush = Theme.Border, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = padding, Margin = new Thickness(0, 0, 0, 16), Background = Theme.Bg };
        }

        void BuildList()
        {
            list.Children.Clear();
            cards.Clear();
            builtFor = DateTime.Today;

            list.Children.Add(BuildTotalCard());
            if (data.Activities.Count == 0)
                list.Children.Add(new TextBlock { Text = "Noch keine Aktivitäten – lege oben rechts deine erste an.", Foreground = Theme.Muted, FontSize = 13, Margin = new Thickness(4, 4, 0, 0) });
            foreach (var a in data.Activities) list.Children.Add(BuildCard(a));

            RefreshAll();
            UpdateRunningUi();
        }

        FrameworkElement BuildTotalCard()
        {
            totalMap = new Heatmap(12, 3, Theme.Greens, d => data.Activities.Sum(a => Days.Get(a, d)));
            totalYear = new TextBlock { Foreground = Theme.Muted, FontSize = 13, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Bottom };

            var left = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(new TextBlock { Text = "Gesamtarbeitszeit", FontSize = 18, FontWeight = FontWeights.SemiBold });
            head.Children.Add(totalYear);
            left.Children.Add(head);
            left.Children.Add(totalMap.Root);
            left.Children.Add(Heatmap.Legend(Theme.Greens, 12, totalMap.Root.Width));

            weekPanel = new StackPanel();
            var right = new Border { Child = weekPanel, BorderBrush = Theme.Border, BorderThickness = new Thickness(1, 0, 0, 0), Padding = new Thickness(24, 0, 0, 0), Margin = new Thickness(24, 0, 0, 0), MinWidth = 220 };

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(right, 1);
            grid.Children.Add(left);
            grid.Children.Add(right);

            var box = Panel(new Thickness(20));
            box.Child = grid;
            return box;
        }

        FrameworkElement BuildCard(Activity a)
        {
            Color color;
            try { color = Theme.Hex(a.Color); } catch { color = Theme.Hex(Theme.Palette[0]); }
            var levels = Theme.LevelsFor(color);
            var c = new Card { A = a };
            c.Map = new Heatmap(10, 3, levels, d => Days.Get(a, d));

            var left = new StackPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            head.Children.Add(new Ellipse { Width = 10, Height = 10, Fill = Theme.B(color), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) });
            head.Children.Add(new TextBlock { Text = a.Name, FontSize = 15, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            c.Year = new TextBlock { Foreground = Theme.Muted, FontSize = 12, Margin = new Thickness(10, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            head.Children.Add(c.Year);
            left.Children.Add(head);
            left.Children.Add(c.Map.Root);
            left.Children.Add(Heatmap.Legend(levels, 10, c.Map.Root.Width));

            var right = new StackPanel { Width = 190, VerticalAlignment = VerticalAlignment.Center };
            c.Timer = new TextBlock { Text = "00:00:00", FontFamily = new FontFamily("Consolas"), FontSize = 26, HorizontalAlignment = HorizontalAlignment.Center };
            c.Today = new TextBlock { Foreground = Theme.Muted, FontSize = 12, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 2, 0, 0) };
            c.Btn = new Button { Width = 150, Height = 36, Margin = new Thickness(0, 12, 0, 0), FontWeight = FontWeights.SemiBold };
            c.Btn.Click += (s, e) => { if (running == a) StopTracking(); else StartTracking(a); };
            var del = new Button { Content = "Löschen", FontSize = 11, Foreground = Theme.Muted, Background = Brushes.Transparent, BorderBrush = Brushes.Transparent, Padding = new Thickness(6, 2, 6, 2), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            del.Click += (s, e) => DeleteActivity(a);
            right.Children.Add(c.Timer);
            right.Children.Add(c.Today);
            right.Children.Add(c.Btn);
            right.Children.Add(del);

            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(right, 2);
            grid.Children.Add(left);
            grid.Children.Add(right);

            c.Box = Panel(new Thickness(16));
            c.Box.Child = grid;
            cards[a.Id] = c;
            return c.Box;
        }

        void BuildWeek()
        {
            weekPanel.Children.Clear();
            weekPanel.Children.Add(new TextBlock { Text = "Letzte 7 Tage", FontSize = 14, FontWeight = FontWeights.SemiBold });

            DateTime from = DateTime.Today.AddDays(-6);
            var rows = data.Activities
                .Select(a => new { A = a, S = Days.SumSince(a, from) + (a == running ? Pending() : 0) })
                .OrderByDescending(x => x.S).ToList();
            long total = rows.Sum(x => x.S), max = rows.Count > 0 ? rows.Max(x => x.S) : 0;

            weekPanel.Children.Add(new TextBlock { Text = Fmt.Duration(total), FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 0) });
            weekPanel.Children.Add(new TextBlock { Text = "insgesamt", FontSize = 12, Foreground = Theme.Muted, Margin = new Thickness(0, 0, 0, 12) });

            foreach (var r in rows)
            {
                var line = new Grid { Margin = new Thickness(0, 6, 0, 3) };
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                line.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var dot = new Ellipse { Width = 8, Height = 8, Fill = Theme.B(Theme.Hex(r.A.Color)), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                var name = new TextBlock { Text = r.A.Name, FontSize = 13, TextTrimming = TextTrimming.CharacterEllipsis };
                var time = new TextBlock { Text = Fmt.Duration(r.S), FontSize = 12, Foreground = Theme.Muted, Margin = new Thickness(8, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(name, 1); Grid.SetColumn(time, 2);
                line.Children.Add(dot); line.Children.Add(name); line.Children.Add(time);
                weekPanel.Children.Add(line);

                var bar = new Grid { Height = 6 };
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(r.S, 0), GridUnitType.Star) });
                bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(max - r.S, 0), GridUnitType.Star) });
                var track = new Border { Background = Theme.Track, CornerRadius = new CornerRadius(3) };
                Grid.SetColumnSpan(track, 2);
                bar.Children.Add(track);
                if (r.S > 0) bar.Children.Add(new Border { Background = Theme.B(Theme.Hex(r.A.Color)), CornerRadius = new CornerRadius(3) });
                weekPanel.Children.Add(bar);
            }
            if (rows.Count == 0)
                weekPanel.Children.Add(new TextBlock { Text = "Noch keine Aktivitäten", FontSize = 12, Foreground = Theme.Muted });
        }

        void RefreshAll()
        {
            DateTime start = Days.GridStart(), today = DateTime.Today;
            totalMap.Refresh();
            totalYear.Text = Fmt.Duration(data.Activities.Sum(a => Days.SumSince(a, start))) + " im letzten Jahr";
            foreach (var c in cards.Values)
            {
                c.Map.Refresh();
                c.Year.Text = Fmt.Duration(Days.SumSince(c.A, start)) + " im letzten Jahr";
                c.Today.Text = "Heute: " + Fmt.Duration(Days.Get(c.A, today) + (c.A == running ? Pending() : 0));
            }
            BuildWeek();
        }

        void UpdateRunningUi()
        {
            foreach (var c in cards.Values)
            {
                bool on = c.A == running;
                c.Btn.Content = on ? "■  Stop" : "▶  Start";
                c.Btn.Background = Theme.B(on ? "#da3633" : "#238636");
                c.Btn.BorderBrush = Theme.B(on ? "#f85149" : "#2ea043");
                c.Box.BorderBrush = on ? Theme.B(Theme.Hex(c.A.Color)) : Theme.Border;
                c.Timer.Foreground = on ? Theme.Text : Theme.Muted;
                if (!on) c.Timer.Text = "00:00:00";
            }
            UpdateLive();
        }

        // ---- tracking

        void StartTracking(Activity a)
        {
            StopTracking();
            running = a;
            segStart = sessionStart = DateTime.Now;
            suspended = false;
            ticks = 0;
            ShowOverlays();
            UpdateRunningUi();
        }

        void StopTracking()
        {
            if (running == null) return;
            Flush();
            running = null;
            CloseOverlays();
            UpdateRunningUi();
            RefreshAll();
        }

        long Pending()
        {
            if (running == null || suspended) return 0;
            DateTime seg = segStart < DateTime.Today ? DateTime.Today : segStart;
            return Math.Max(0, (long)(DateTime.Now - seg).TotalSeconds);
        }

        // moves elapsed time into the day buckets (split at midnight) and saves
        void Flush()
        {
            if (running == null || suspended) return;
            DateTime now = DateTime.Now;
            while (segStart.Date < now.Date)
            {
                DateTime next = segStart.Date.AddDays(1);
                Days.Add(running, segStart.Date, (long)(next - segStart).TotalSeconds);
                segStart = next;
            }
            long sec = (long)(now - segStart).TotalSeconds;
            if (sec > 0)
            {
                Days.Add(running, segStart.Date, sec);
                segStart = segStart.AddSeconds(sec);
            }
            Save();
        }

        void Save()
        {
            try { Store.Save(data); Title = "TimeTracker"; }
            catch (Exception ex) { Title = "TimeTracker – Speichern fehlgeschlagen: " + ex.Message; }
        }

        void Tick(object sender, EventArgs e)
        {
            if (DateTime.Today != builtFor) { Flush(); BuildList(); return; }
            if (running == null) return;
            if (++ticks % 15 == 0) { Flush(); RefreshAll(); }
            UpdateLive();
        }

        void UpdateLive()
        {
            if (running == null) return;
            string clock = Fmt.Clock(DateTime.Now - sessionStart);
            Card c;
            if (cards.TryGetValue(running.Id, out c))
            {
                c.Timer.Text = clock;
                c.Today.Text = "Heute: " + Fmt.Duration(Days.Get(running, DateTime.Today) + Pending());
            }
            foreach (var o in overlays) o.SetTime(clock);
        }

        // don't count time while the PC sleeps
        void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            Dispatcher.Invoke(new Action(() =>
            {
                if (running == null) return;
                if (e.Mode == PowerModes.Suspend && !suspended)
                {
                    Flush();
                    suspended = true;
                    suspendAt = DateTime.Now;
                }
                else if (e.Mode == PowerModes.Resume && suspended)
                {
                    DateTime now = DateTime.Now;
                    sessionStart += now - suspendAt;
                    segStart = now;
                    suspended = false;
                }
            }));
        }

        // ---- overlays (one per monitor, top right)

        void ShowOverlays()
        {
            CloseOverlays();
            if (running == null) return;
            double scale = 1;
            var src = PresentationSource.FromVisual(this);
            if (src != null && src.CompositionTarget != null) scale = src.CompositionTarget.TransformToDevice.M11;
            Color color;
            try { color = Theme.Hex(running.Color); } catch { color = Colors.White; }
            foreach (var screen in System.Windows.Forms.Screen.AllScreens)
            {
                var wa = screen.WorkingArea;
                var o = new Overlay(running.Name, color, wa.Right / scale - 12, wa.Top / scale + 12);
                o.Show();
                overlays.Add(o);
            }
        }

        void CloseOverlays()
        {
            foreach (var o in overlays) o.Close();
            overlays.Clear();
        }
    }

    public static class Program
    {
        [STAThread]
        public static void Main(string[] args)
        {
            for (int i = 0; i + 1 < args.Length; i++)
                if (args[i] == "--data") Store.FilePath = System.IO.Path.GetFullPath(args[i + 1]);

            bool created;
            var mutex = new Mutex(true, "TimeTracker_SingleInstance_" + Store.FilePath.ToLowerInvariant().GetHashCode(), out created);
            if (!created) { MessageBox.Show("TimeTracker läuft bereits.", "TimeTracker"); return; }

            var app = new Application { ShutdownMode = ShutdownMode.OnMainWindowClose };
            app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Parse(Theme.Styles));
            app.Run(new MainWindow());
            GC.KeepAlive(mutex);
        }
    }
}
