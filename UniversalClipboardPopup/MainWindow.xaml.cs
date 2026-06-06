using System;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace UniversalClipboardPopup;

public partial class MainWindow : Window
{
    private static readonly string SyncRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "UniversalClipboard",
        "Synced");

    private readonly ObservableCollection<ClipboardEntry> _entries = [];
    private readonly FileSystemWatcher[] _watchers;
    private readonly FirestoreTextSyncService? _firestoreSync;
    private readonly DispatcherTimer _firebaseTimer;
    private ClipboardEntry[] _firebaseTextEntries = [];
    private readonly int[] _hotkeyIds = [1001, 1002];
    private IntPtr _lastForegroundWindow;
    private HwndSource? _source;

    public MainWindow()
    {
        InitializeComponent();
        EnsureSyncFolders();
        ClipboardList.ItemsSource = _entries;
        _watchers = CreateWatchers();
        _firestoreSync = FirestoreTextSyncService.TryCreate();
        _firebaseTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _firebaseTimer.Tick += async (_, _) => await RefreshFirebaseTextAsync();
        SourceInitialized += OnSourceInitialized;
        Deactivated += (_, _) => Hide();
        Loaded += async (_, _) =>
        {
            RefreshFeed();
            await RefreshFirebaseTextAsync();
            _firebaseTimer.Start();
        };
        Closed += (_, _) =>
        {
            _firebaseTimer.Stop();
            UnregisterHotkeys();
            DisposeWatchers();
        };
    }

    private static void EnsureSyncFolders()
    {
        Directory.CreateDirectory(Path.Combine(SyncRoot, "Images"));
        Directory.CreateDirectory(Path.Combine(SyncRoot, "Videos"));
        Directory.CreateDirectory(Path.Combine(SyncRoot, "Files"));
    }

    private FileSystemWatcher[] CreateWatchers()
    {
        return
        [
            CreateWatcher(Path.Combine(SyncRoot, "Images")),
            CreateWatcher(Path.Combine(SyncRoot, "Videos")),
            CreateWatcher(Path.Combine(SyncRoot, "Files"))
        ];
    }

    private FileSystemWatcher CreateWatcher(string folder)
    {
        var watcher = new FileSystemWatcher(folder)
        {
            EnableRaisingEvents = true,
            IncludeSubdirectories = false,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.CreationTime
        };

        watcher.Created += (_, _) => Dispatcher.Invoke(RefreshFeed);
        watcher.Deleted += (_, _) => Dispatcher.Invoke(RefreshFeed);
        watcher.Renamed += (_, _) => Dispatcher.Invoke(RefreshFeed);
        watcher.Changed += (_, _) => Dispatcher.Invoke(RefreshFeed);

        return watcher;
    }

    private void RefreshFeed()
    {
        if (ClipboardList is null)
        {
            return;
        }

        _entries.Clear();

        foreach (ClipboardEntry entry in _firebaseTextEntries)
        {
            _entries.Add(entry);
        }

        foreach (ClipboardEntry entry in GetSyncedFileEntries())
        {
            _entries.Add(entry);
        }
    }

    private async Task RefreshFirebaseTextAsync()
    {
        if (_firestoreSync is null)
        {
            return;
        }

        ClipboardEntry[] textEntries = await _firestoreSync.GetTextEntriesAsync();
        _firebaseTextEntries = textEntries;
        RefreshFeed();
    }

    private async void ClearAll_Click(object sender, RoutedEventArgs e)
    {
        _firebaseTimer.Stop();

        if (_firestoreSync is not null)
        {
            await _firestoreSync.DeleteAllTextEntriesAsync();
        }

        _firebaseTextEntries = [];
        RefreshFeed();
        _firebaseTimer.Start();
    }

    private static ClipboardEntry[] GetSyncedFileEntries()
    {
        return Directory.EnumerateFiles(SyncRoot, "*", SearchOption.AllDirectories)
            .Select(path => new FileInfo(path))
            .OrderByDescending(file => file.LastWriteTimeUtc)
            .Select(file => new ClipboardEntry(GetKind(file.FullName), file.Name, file.FullName))
            .ToArray();
    }

    private static string GetKind(string path)
    {
        string extension = Path.GetExtension(path).ToLowerInvariant();

        if (extension is ".png" or ".jpg" or ".jpeg" or ".webp" or ".bmp" or ".gif")
        {
            return "Img";
        }

        if (extension is ".mp4" or ".mov" or ".mkv" or ".webm" or ".avi")
        {
            return "Video";
        }

        return "File";
    }

    private async void ClipboardCard_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ClipboardEntry entry })
        {
            return;
        }

        if (entry.LocalPath is not null && File.Exists(entry.LocalPath))
        {
            var files = new StringCollection { entry.LocalPath };
            Clipboard.SetFileDropList(files);
            await PasteIntoLastWindowAsync();
            return;
        }

        Clipboard.SetText(entry.Text ?? entry.Title);
        await PasteIntoLastWindowAsync();
    }

    private void Close_Click(object sender, RoutedEventArgs e)
    {
        Hide();
    }

    private void WindowDragArea_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed)
        {
            DragMove();
        }
    }

    private void DisposeWatchers()
    {
        foreach (FileSystemWatcher watcher in _watchers)
        {
            watcher.Dispose();
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        _source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        _source?.AddHook(WndProc);

        IntPtr handle = new WindowInteropHelper(this).Handle;
        bool registeredWinShortcut = RegisterHotKey(handle, _hotkeyIds[0], ModWin | ModShift, VirtualKeyU);

        if (!registeredWinShortcut)
        {
            RegisterHotKey(handle, _hotkeyIds[1], ModControl | ModAlt, VirtualKeyU);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmHotkey && _hotkeyIds.Contains(wParam.ToInt32()))
        {
            TogglePopup();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void TogglePopup()
    {
        if (IsVisible && IsActive)
        {
            Hide();
            return;
        }

        CaptureForegroundWindow();
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void CaptureForegroundWindow()
    {
        IntPtr currentForeground = GetForegroundWindow();
        IntPtr ownWindow = new WindowInteropHelper(this).Handle;

        if (currentForeground != IntPtr.Zero && currentForeground != ownWindow)
        {
            _lastForegroundWindow = currentForeground;
        }
    }

    private async Task PasteIntoLastWindowAsync()
    {
        Hide();

        if (_lastForegroundWindow == IntPtr.Zero)
        {
            return;
        }

        SetForegroundWindow(_lastForegroundWindow);
        await Task.Delay(120);
        SendCtrlV();
    }

    private static void SendCtrlV()
    {
        keybd_event(VirtualKeyControl, 0, 0, UIntPtr.Zero);
        keybd_event(VirtualKeyVByte, 0, 0, UIntPtr.Zero);
        keybd_event(VirtualKeyVByte, 0, KeyEventFKeyUp, UIntPtr.Zero);
        keybd_event(VirtualKeyControl, 0, KeyEventFKeyUp, UIntPtr.Zero);
    }

    private void UnregisterHotkeys()
    {
        IntPtr handle = new WindowInteropHelper(this).Handle;

        foreach (int hotkeyId in _hotkeyIds)
        {
            UnregisterHotKey(handle, hotkeyId);
        }

        _source?.RemoveHook(WndProc);
    }

    private const int WmHotkey = 0x0312;
    private const uint ModAlt = 0x0001;
    private const uint ModControl = 0x0002;
    private const uint ModShift = 0x0004;
    private const uint ModWin = 0x0008;
    private const uint VirtualKeyU = 0x55;
    private const byte VirtualKeyControl = 0x11;
    private const byte VirtualKeyVByte = 0x56;
    private const uint KeyEventFKeyUp = 0x0002;

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
}

public sealed class FirestoreTextSyncService
{
    private const string UserId = "demo-user";
    private static readonly HttpClient HttpClient = new();

    private readonly string _projectId;
    private readonly string _apiKey;

    private FirestoreTextSyncService(string projectId, string apiKey)
    {
        _projectId = projectId;
        _apiKey = apiKey;
    }

    public static FirestoreTextSyncService? TryCreate()
    {
        string? configPath = FindFirebaseConfigPath();

        if (configPath is null)
        {
            return null;
        }

        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(configPath));
        JsonElement root = document.RootElement;

        string? projectId = root
            .GetProperty("project_info")
            .GetProperty("project_id")
            .GetString();

        string? apiKey = root
            .GetProperty("client")[0]
            .GetProperty("api_key")[0]
            .GetProperty("current_key")
            .GetString();

        return string.IsNullOrWhiteSpace(projectId) || string.IsNullOrWhiteSpace(apiKey)
            ? null
            : new FirestoreTextSyncService(projectId, apiKey);
    }

    public async Task<ClipboardEntry[]> GetTextEntriesAsync()
    {
        try
        {
            string url =
                $"https://firestore.googleapis.com/v1/projects/{_projectId}/databases/(default)/documents/users/{UserId}/clipboardItems" +
                $"?pageSize=30&orderBy=createdAt%20desc&key={_apiKey}";

            using HttpResponseMessage response = await HttpClient.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                return [];
            }

            string json = await response.Content.ReadAsStringAsync();
            using JsonDocument document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("documents", out JsonElement documents))
            {
                return [];
            }

            return documents
                .EnumerateArray()
                .Select(ParseDocument)
                .Where(entry => entry is not null)
                .Cast<ClipboardEntry>()
                .ToArray();
        }
        catch
        {
            return [];
        }
    }

    public async Task DeleteAllTextEntriesAsync()
    {
        try
        {
            string url =
                $"https://firestore.googleapis.com/v1/projects/{_projectId}/databases/(default)/documents/users/{UserId}/clipboardItems" +
                $"?pageSize=100&orderBy=createdAt%20desc&key={_apiKey}";

            using HttpResponseMessage response = await HttpClient.GetAsync(url);

            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            string json = await response.Content.ReadAsStringAsync();
            using JsonDocument document = JsonDocument.Parse(json);

            if (!document.RootElement.TryGetProperty("documents", out JsonElement documents))
            {
                return;
            }

            string[] textDocumentNames = documents
                .EnumerateArray()
                .Where(IsTextDocument)
                .Select(doc => doc.GetProperty("name").GetString())
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Cast<string>()
                .ToArray();

            foreach (string documentName in textDocumentNames)
            {
                string deleteUrl = $"https://firestore.googleapis.com/v1/{documentName}?key={_apiKey}";
                using HttpResponseMessage deleteResponse = await HttpClient.DeleteAsync(deleteUrl);
            }
        }
        catch
        {
            // Keep the popup responsive if Firestore is temporarily unavailable.
        }
    }

    private static bool IsTextDocument(JsonElement document)
    {
        if (!document.TryGetProperty("fields", out JsonElement fields))
        {
            return false;
        }

        return ReadString(fields, "type") == "text" && !ReadBoolean(fields, "deleted");
    }

    private static ClipboardEntry? ParseDocument(JsonElement document)
    {
        if (!document.TryGetProperty("fields", out JsonElement fields))
        {
            return null;
        }

        string type = ReadString(fields, "type");
        bool deleted = ReadBoolean(fields, "deleted");

        if (deleted || type != "text")
        {
            return null;
        }

        string text = ReadString(fields, "text");
        string title = ReadString(fields, "title");

        if (string.IsNullOrWhiteSpace(text) && string.IsNullOrWhiteSpace(title))
        {
            return null;
        }

        return new ClipboardEntry("Text", string.IsNullOrWhiteSpace(title) ? text : title, null, text);
    }

    private static string ReadString(JsonElement fields, string name)
    {
        if (!fields.TryGetProperty(name, out JsonElement field))
        {
            return "";
        }

        return field.TryGetProperty("stringValue", out JsonElement value)
            ? value.GetString() ?? ""
            : "";
    }

    private static bool ReadBoolean(JsonElement fields, string name)
    {
        return fields.TryGetProperty(name, out JsonElement field)
            && field.TryGetProperty("booleanValue", out JsonElement value)
            && value.GetBoolean();
    }

    private static string? FindFirebaseConfigPath()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);

        while (directory is not null)
        {
            string candidate = Path.Combine(directory.FullName, "android", "app", "google-services.json");

            if (File.Exists(candidate))
            {
                return candidate;
            }

            directory = directory.Parent;
        }

        return null;
    }
}

public sealed class CardWidthConverter : IMultiValueConverter
{
    private const double Gap = 4;
    private const double MinimumMediaWidth = 135;

    public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
    {
        string kind = values.ElementAtOrDefault(0) as string ?? "";
        double availableWidth = values.ElementAtOrDefault(1) is double width && width > 0 ? width : 320;

        if (kind is not ("Img" or "Video"))
        {
            return Math.Max(180, availableWidth - Gap);
        }

        int columns = Math.Max(1, (int)Math.Floor(availableWidth / MinimumMediaWidth));
        columns = Math.Min(columns, 3);

        double totalGap = Gap * columns;
        return Math.Max(120, Math.Floor((availableWidth - totalGap) / columns));
    }

    public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
    {
        throw new NotSupportedException();
    }
}

public sealed record ClipboardEntry(string Kind, string Title, string? LocalPath, string? Text = null)
{
    public Visibility TextCardVisibility =>
        IsMedia ? Visibility.Collapsed : Visibility.Visible;

    public Visibility MediaCardVisibility =>
        IsMedia ? Visibility.Visible : Visibility.Collapsed;

    public Visibility VideoPlayVisibility =>
        Kind == "Video" ? Visibility.Visible : Visibility.Collapsed;

    public string PreviewGlyph =>
        Kind == "Video" ? "\uE714" : "\uE91B";

    public Brush PreviewBrush =>
        Kind switch
        {
            "Video" => CreatePreviewBrush(Color.FromRgb(42, 43, 54), Color.FromRgb(86, 62, 130)),
            "Img" => CreatePreviewBrush(Color.FromRgb(42, 63, 73), Color.FromRgb(62, 118, 108)),
            _ => Brushes.Transparent
        };

    private bool IsMedia => Kind is "Img" or "Video";

    private static LinearGradientBrush CreatePreviewBrush(Color start, Color end)
    {
        return new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 1),
            GradientStops =
            [
                new GradientStop(start, 0),
                new GradientStop(end, 1)
            ]
        };
    }
}
