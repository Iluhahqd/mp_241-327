using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using AutoPulse.Core;

namespace AutoPulse.Desktop;

public partial class MainWindow
{
    private async Task NewAsync()
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            if (await JournalDialogs.EditCarAsync(this, null) is { } journal && await ResolveUnsavedAsync())
            {
                OpenSession(journal, null);
                Status.Text = "Новый журнал создан. Добавьте записи о пробеге и работы в регламент.";
            }
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task OpenAsync()
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть автожурнал",
                FileTypeFilter = [JournalFileType]
            });
            if (files.Count == 0)
                return;
            if (files[0].TryGetLocalPath() is not { } path)
            {
                Status.Text = "Выберите локальный файл журнала.";
                return;
            }

            Status.Text = "Читаю журнал…";
            var journal = await JournalFile.ReadAsync(path);
            if (!await ResolveUnsavedAsync())
            {
                Status.Text = "Открытие отменено.";
                return;
            }
            if (string.Equals(path, _session.Path, OperatingSystem.IsWindows() ?
                    StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                journal = await JournalFile.ReadAsync(path);

            OpenSession(journal, path);
            Status.Text = $"Открыт файл «{Path.GetFileName(path)}».";
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            var message = error is JsonException ? "Проверьте, что выбран файл Автопульса в формате JSON." : error.Message;
            Status.Text = "Журнал не открыт.";
            await JournalDialogs.ShowMessageAsync(this, "Не удалось открыть журнал", message);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private void OpenSession(Journal journal, string? path, bool demo = false)
    {
        ClearFilters();
        _isDemo = demo || journal.Garage.Example;
        ClearStudio();
        SwitchPage(Page.Home);
        if (!demo && path is null)
            _session.StartNew(journal);
        else
            _session.Open(journal, path);
        BodyScroll.Offset = new Vector(0, 0);
    }

    private async Task SaveAsync(bool saveAs)
    {
        if (_fileOperation)
            return;

        _fileOperation = true;
        try
        {
            await WriteAsync(saveAs);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task<bool> WriteAsync(bool saveAs)
    {
        try
        {
            var path = saveAs ? null : _session.Path;
            if (path is null)
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить автожурнал",
                    SuggestedFileName = _session.Path is { } current ? Path.GetFileName(current) : "journal.autopulse.json",
                    DefaultExtension = "json",
                    FileTypeChoices = [JournalFileType],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return false;
                if (file.TryGetLocalPath() is not { } localPath)
                {
                    Status.Text = "Выберите локальную папку для сохранения.";
                    return false;
                }
                path = localPath;
            }

            var snapshot = _session.Current;
            Status.Text = "Сохраняю журнал…";
            await Task.Run(() => JournalFile.WriteAsync(path, snapshot));
            _isDemo = snapshot.Garage.Example;
            _session.MarkSaved(snapshot, path);
            Status.Text = _session.IsDirty ? "Пока шла запись, журнал изменился. Сохраните его ещё раз."
                : $"Сохранено в «{Path.GetFileName(path)}».";
            return !_session.IsDirty;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Status.Text = "Журнал не сохранён.";
            await JournalDialogs.ShowMessageAsync(this, "Не удалось сохранить журнал", error.Message);
            return false;
        }
    }

    private async Task<bool> ResolveUnsavedAsync()
    {
        if (!_session.IsDirty)
            return true;

        var decision = await JournalDialogs.AskSaveAsync(this);
        return decision == SaveDecision.Discard || decision == SaveDecision.Save && await WriteAsync(saveAs: false);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose)
            return;

        args.Cancel = _fileOperation || _confirmingClose || _session.IsDirty || _settingsGate.CurrentCount == 0;
        if (!args.Cancel || _fileOperation || _confirmingClose)
            return;

        _confirmingClose = true;
        try
        {
            if (!await ResolveUnsavedAsync())
                return;

            await _settingsGate.WaitAsync();
            _settingsGate.Release();
            _allowClose = true;
            Dispatcher.UIThread.Post(Close);
        }
        finally
        {
            _confirmingClose = false;
        }
    }

    private static bool IsFileProblem(Exception error) =>
        error is IOException or UnauthorizedAccessException or JsonException or ArgumentException or InvalidDataException or NotSupportedException;
}
