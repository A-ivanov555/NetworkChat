using System.Collections.ObjectModel;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Chat.Shared;

namespace Chat.Client;

public partial class MainWindow : Window
{
    public static readonly RoutedCommand MoreCommand = new();
    public static readonly RoutedCommand SavePhotoCommand = new();

    private readonly ObservableCollection<object> _lines = new();
    private readonly Dictionary<Guid, BitmapSource> _faces = new();
    private readonly DispatcherTimer _toastTimer = new() { Interval = TimeSpan.FromSeconds(4) };
    private ChatConnection? _chat;
    private CancellationTokenSource? _lifetime;
    private Settings _settings = Settings.Load();
    private DateOnly? _lastDay;
    private bool _readingHistory;
    private bool _follow = true;
    private bool _scrollScheduled;

    public MainWindow()
    {
        InitializeComponent();
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);
        Feed.ItemsSource = _lines;
        Nick.Text = _settings.Nick;
        Address.Text = _settings.Address;
        Port.Text = _settings.Port.ToString();
        ApplyLook(_settings);
        _toastTimer.Tick += (_, _) => { ToastBox.Visibility = Visibility.Collapsed; _toastTimer.Stop(); };
        Loaded += (_, _) => { Nick.Focus(); Nick.SelectAll(); };
    }

    private void Toast(string message)
    {
        ToastText.Text = message;
        ToastBox.Visibility = Visibility.Visible;
        _toastTimer.Stop();
        _toastTimer.Start();
    }

    private async void Connect(object sender, RoutedEventArgs e)
    {
        if (_chat != null || Preferences.IsVisible) return;
        string name = Nick.Text.Trim();
        if (name.Length == 0) { LoginError.Text = "Введите имя."; Nick.Focus(); return; }
        if (!IPAddress.TryParse(Address.Text.Trim(), out var ip) ||
            ip.AddressFamily != AddressFamily.InterNetwork || Address.Text.Trim().Split('.').Length != 4)
        { LoginError.Text = "Укажите IPv4-адрес сервера, например 127.0.0.1."; return; }
        if (!int.TryParse(Port.Text, out int port) || port is < 1 or > 65535)
        { LoginError.Text = "Порт должен быть от 1 до 65535."; return; }

        LoginError.Text = "";
        Login.IsEnabled = false;
        ConnectButton.Content = "Подключение…";
        var client = _chat = new ChatConnection();
        var lifetime = _lifetime = new CancellationTokenSource();
        var ct = lifetime.Token;
        try
        {
            await client.ConnectAsync(ip, port, name, _settings.Avatar ?? Pictures.AssetBytes(Pictures.DefaultFace), ct);
            if (client != _chat) return;
            _settings.Nick = name;
            _settings.Address = ip.ToString();
            _settings.Port = port;
            SavePreferences();
            ConnectionInfo.Text = $"Подключено  ·  {ip}:{port}";
            Login.Visibility = Visibility.Collapsed;
            ChatPane.Visibility = Visibility.Visible;
            _readingHistory = true;
            _follow = true;
            Title = $"Сетевой чат — {name}";
            Draft.Focus();
            // Получение, разбор JSON и декодирование фото выполняются вне потока WPF.
            await Task.Run(() => ListenAsync(client, ct), ct);
        }
        catch (Exception ex)
        {
            if (client != _chat) return;
            string message = ex switch
            {
                InvalidDataException => ex.Message,
                OperationCanceledException => "Сервер не ответил. Проверьте адрес и порт.",
                _ when ChatPane.IsVisible => "Соединение потеряно. Сервер недоступен. Подключитесь ещё раз.",
                _ => "Не удалось подключиться. Проверьте IP-адрес, порт и запуск сервера."
            };
            EndSession(message);
        }
        finally { lifetime.Dispose(); }
    }

    private async Task ListenAsync(ChatConnection connection, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            var packet = await connection.ReceiveAsync(ct).ConfigureAwait(false);
            BitmapSource? preview = null;
            if (packet is { Kind: Kind.Post, Data: not null })
            {
                try { preview = Pictures.Decode(packet.Data, 650); }
                catch (Exception) { /* Ошибка одной картинки не завершает сеанс. */ }
            }
            await Dispatcher.InvokeAsync(() =>
            {
                if (_chat == connection) Receive(packet, preview, connection.Me);
            }, DispatcherPriority.Background, ct);
        }
    }

    private void Receive(Packet p, BitmapSource? preview, Person me)
    {
        switch (p.Kind)
        {
            case Kind.Ready:
                _readingHistory = false;
                ToBottom();
                break;
            case Kind.Roster:
                ShowPeople(p.People ?? [], me.Session);
                if (p.Text != null)
                {
                    AddDay(p.Time);
                    _lines.Add(new Notice($"{p.Text}  ·  {p.Time.LocalDateTime:HH:mm}"));
                }
                break;
            case Kind.Post when p.Author is { } person:
                AddDay(p.Time);
                bool mine = person.Session == me.Session;
                if (!_faces.TryGetValue(person.Session, out var avatar))
                    _faces[person.Session] = avatar = Pictures.Avatar(person.Avatar, person.Name);
                string body = p.Text ?? "";
                if (p.HasPhoto && preview == null) body += " [Не удалось открыть изображение]";
                var line = new ChatLine(p.Id, person.Session, person.Name + (mine ? " (вы)" : ""),
                    body, p.Time.LocalDateTime.ToString("HH:mm") + (p.Edited ? " · изм." : ""),
                    mine, Pictures.ColorIndex(person.Name), avatar, preview != null, preview);
                if (mine && !_readingHistory) line.SentAtTicks = Environment.TickCount64;
                _lines.Add(line);
                if (mine) _follow = true;
                break;
            case Kind.Edit:
            case Kind.Delete:
                ReplaceMessage(p);
                break;
            case Kind.File when p.Data != null:
                SaveOriginal(p.Id, p.Data);
                break;
            case Kind.Error:
                Toast(p.Text ?? "Ошибка сервера.");
                break;
        }
        if (!_readingHistory && _follow) ToBottom();
    }

    private void AddDay(DateTimeOffset utc)
    {
        var date = DateOnly.FromDateTime(utc.LocalDateTime);
        if (_lastDay == date) return;
        _lastDay = date;
        _lines.Add(new Notice(date == DateOnly.FromDateTime(DateTime.Today) ? "Сегодня" : date.ToString("dd.MM.yyyy")));
    }

    private void ShowPeople(Person[] people, Guid me)
    {
        var list = new List<Participant>();
        foreach (var user in people)
        {
            var face = Pictures.Avatar(user.Avatar, user.Name);
            _faces[user.Session] = face;
            list.Add(new Participant(user.Name + (user.Session == me ? " (вы)" : ""), face));
        }
        for (int i = 0; i < _lines.Count; i++)
        {
            if (_lines[i] is ChatLine m && _faces.TryGetValue(m.Session, out var face) && m.Avatar != face)
                _lines[i] = m with { Avatar = face };
        }
        Roster.ItemsSource = list;
        Count.Text = list.Count.ToString();
    }

    private void ReplaceMessage(Packet packet)
    {
        for (int i = _lines.Count - 1; i >= 0; i--)
        {
            if (_lines[i] is not ChatLine line || line.Id != packet.Id) continue;
            if (packet.Kind == Kind.Delete)
            {
                _lines.RemoveAt(i);
                if (_editing?.Id == packet.Id) ResetComposer();
            }
            else _lines[i] = line with { Body = packet.Text ?? "", Stamp = line.OriginalTime + " · изм." };
            break;
        }
    }

    private void ScrollChanged(object sender, ScrollChangedEventArgs e)
    {
        if (e.OriginalSource is not ScrollViewer scroll || _readingHistory) return;
        var distance = scroll.ScrollableHeight - scroll.VerticalOffset;
        if (e.ExtentHeightChange == 0 && !_scrollScheduled) _follow = distance < 35;
        Down.Visibility = distance > 80 && !_follow ? Visibility.Visible : Visibility.Collapsed;
    }

    private void ToBottom()
    {
        if (_scrollScheduled || _lines.Count == 0) return;
        _scrollScheduled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_follow && _lines.Count > 0) Feed.ScrollIntoView(_lines[^1]);
            _scrollScheduled = false;
        });
    }

    private void JumpDown(object sender, RoutedEventArgs e) { _follow = true; ToBottom(); }
    private void Disconnect(object sender, RoutedEventArgs e) => EndSession("");

    private void ClosedWindow(object? sender, EventArgs e)
    {
        _toastTimer.Stop();
        _lifetime?.Cancel();
        _chat?.Dispose();
        _chat = null;
    }

    private void EndSession(string message)
    {
        _chat?.Dispose();
        _chat = null;
        _lifetime?.Cancel();
        _lifetime = null;
        if (_pending != null) CancelSettings(this, new RoutedEventArgs());
        _faces.Clear();
        _lines.Clear();
        _lastDay = null;
        Roster.ItemsSource = null;
        Down.Visibility = ToastBox.Visibility = ChatPane.Visibility = Visibility.Collapsed;
        Login.Visibility = Visibility.Visible;
        Login.IsEnabled = true;
        LoginError.Text = message;
        ConnectButton.Content = "Подключиться";
        Title = "Сетевой чат";
        ResetComposer();
        Nick.Focus();
    }

    private void Keys(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_pending != null) CancelSettings(sender, e);
            else if (_editing != null || _attachment != null) CancelAction(sender, e);
            else if (_chat != null && !Login.IsEnabled && Login.IsVisible) EndSession("");
            e.Handled = true;
        }
        if (e.Key != Key.Enter || _pending != null || Keyboard.FocusedElement is Button) return;
        if (Login.IsVisible && Login.IsEnabled) Connect(this, e);
        else if (Draft.IsKeyboardFocused && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) Send(this, e);
        else return;
        e.Handled = true;
    }
}
