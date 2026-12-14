using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Controls.Primitives;
using Chat.Shared;
using Microsoft.Win32;

namespace Chat.Client;

public partial class MainWindow
{
    private byte[]? _attachment;
    private ChatLine? _editing;

    private async Task<bool> Transmit(Packet packet)
    {
        var client = _chat;
        if (client == null || _lifetime == null) return false;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            await Task.Run(() => client.SendAsync(packet, limit.Token));
            return client == _chat;
        }
        catch (Exception)
        {
            if (client == _chat) EndSession("Соединение прервано. Подключитесь ещё раз.");
            return false;
        }
    }

    private async void Send(object sender, RoutedEventArgs e)
    {
        if (_chat == null || !SendButton.IsEnabled) return;
        string text = Draft.Text.Trim();
        if (text.Length == 0 && _attachment == null && _editing?.HasPhoto != true)
        {
            Draft.Focus();
            return;
        }
        var packet = _editing == null
            ? new Packet(Kind.Post) { Text = text, Data = _attachment }
            : new Packet(Kind.Edit) { Id = _editing.Id, Text = text };
        SendButton.IsEnabled = Draft.IsEnabled = AttachButton.IsEnabled = false;
        bool sent = await Transmit(packet);
        SendButton.IsEnabled = Draft.IsEnabled = true;
        if (sent) ResetComposer();
    }

    private void DraftChanged(object sender, TextChangedEventArgs e) =>
        Hint.Visibility = Draft.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

    private void ResetComposer()
    {
        _attachment = null;
        _editing = null;
        ComposerInfo.Visibility = Visibility.Collapsed;
        PendingImage.Source = null;
        AttachButton.IsEnabled = true;
        SendLabel.Text = "Отправить";
        Hint.Text = "Напишите сообщение…";
        Draft.Clear();
        if (ChatPane.IsVisible) Draft.Focus();
    }

    private void CancelAction(object sender, RoutedEventArgs e)
    {
        string keep = _editing == null ? Draft.Text : "";
        ResetComposer();
        Draft.Text = keep;
        Draft.CaretIndex = keep.Length;
    }

    private string? SelectImage(string title)
    {
        var dialog = new OpenFileDialog
        {
            Title = title, Filter = "Изображения (*.png, *.jpg, *.jpeg)|*.png;*.jpg;*.jpeg"
        };
        return dialog.ShowDialog(this) == true ? dialog.FileName : null;
    }

    private async void Attach(object sender, RoutedEventArgs e)
    {
        var connection = _chat;
        string? path = SelectImage("Прикрепить фотографию до 5 МБ");
        if (path == null || connection == null) return;
        try
        {
            if (new FileInfo(path).Length > Limits.Photo) { Toast("Выберите изображение до 5 МБ."); return; }
            byte[] data = await File.ReadAllBytesAsync(path);
            if (!Limits.IsImage(data, Limits.Photo)) { Toast("Поддерживаются PNG и JPEG до 5 МБ."); return; }
            var thumb = await Task.Run(() => Pictures.Decode(data, 150));
            if (_chat != connection || _editing != null) return;
            _attachment = data;
            PendingImage.Source = thumb;
            PendingImage.Visibility = ComposerInfo.Visibility = Visibility.Visible;
            ActionInfo.Text = Path.GetFileName(path);
            Hint.Text = "Добавьте подпись…";
            Draft.Focus();
        }
        catch (Exception) { Toast("Не удалось открыть изображение. Проверьте файл."); }
    }

    private void OpenMenu(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is not ChatLine { Mine: true } line || !SendButton.IsEnabled) return;
        var menu = new ContextMenu
        {
            PlacementTarget = e.OriginalSource as UIElement,
            Placement = PlacementMode.Bottom,
            Background = ThemeBrush("Paper"), BorderBrush = ThemeBrush("Line"),
            Foreground = ThemeBrush("Ink"), FontSize = 15, MinWidth = 164, Padding = new Thickness(5)
        };
        var edit = new MenuItem { Header = "Изменить", Padding = new Thickness(9,6,12,6) };
        var remove = new MenuItem { Header = "Удалить", Foreground = ThemeBrush("Danger"), Padding = new Thickness(9,6,12,6) };
        edit.Click += (_, _) =>
        {
            ResetComposer();
            _editing = line;
            AttachButton.IsEnabled = false;
            ComposerInfo.Visibility = Visibility.Visible;
            ActionInfo.Text = line.HasPhoto ? "Редактирование подписи" : "Редактирование сообщения";
            PendingImage.Source = line.Thumb;
            PendingImage.Visibility = line.HasPhoto ? Visibility.Visible : Visibility.Collapsed;
            SendLabel.Text = "Сохранить";
            Draft.Text = line.Body;
            Draft.SelectAll();
            Draft.Focus();
        };
        remove.Click += async (_, _) =>
        {
            if (MessageBox.Show(this, "Удалить сообщение у всех участников?", "Сетевой чат",
                MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes)
                await Transmit(new Packet(Kind.Delete) { Id = line.Id });
        };
        menu.Items.Add(edit);
        menu.Items.Add(remove);
        menu.IsOpen = true;
    }

    private async void Download(object sender, ExecutedRoutedEventArgs e)
    {
        if (e.Parameter is ChatLine line)
            await Transmit(new Packet(Kind.Download) { Id = line.Id });
    }

    private async void SaveOriginal(long id, byte[] bytes)
    {
        if (!Limits.IsImage(bytes, Limits.Photo)) { Toast("Некорректное изображение."); return; }
        string ext = Limits.IsPng(bytes) ? "png" : "jpg";
        var dialog = new SaveFileDialog
        {
            FileName = $"Фото-{id}.{ext}", Filter = $"Изображение (*.{ext})|*.{ext}", DefaultExt = "." + ext
        };
        try
        {
            if (dialog.ShowDialog(this) != true) return;
            await File.WriteAllBytesAsync(dialog.FileName, bytes);
            Toast("Изображение сохранено.");
        }
        catch (Exception) { Toast("Не удалось сохранить файл. Выберите другую папку."); }
    }
}
