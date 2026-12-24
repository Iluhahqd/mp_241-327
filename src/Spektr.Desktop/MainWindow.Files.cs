using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Spektr.Core;

namespace Spektr.Desktop;

public partial class MainWindow
{
    private async void OpenClicked(object? sender, RoutedEventArgs args) => await OpenAsync();
    private async void SaveClicked(object? sender, RoutedEventArgs args) => await SaveAsync();
    private async void SaveAsClicked(object? sender, RoutedEventArgs args) => await SaveAsync(saveAs: true);
    private async void ExportClicked(object? sender, RoutedEventArgs args) => await ShowExportAsync();
    private async void HelpClicked(object? sender, RoutedEventArgs args) => await Dialogs.ShowHelpAsync(this);

    private async Task OpenAsync()
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        _fileOperation = true;
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Открыть градиент",
                FileTypeFilter = [GradientFileType]
            });
            if (files.Count == 0)
                return;

            var path = files[0].TryGetLocalPath();
            if (path is null)
            {
                Status.Text = "Выберите локальный файл.";
                return;
            }

            if (!await ResolveUnsavedAsync())
                return;

            var gradient = await GradientFile.LoadAsync(path);
            _session.Open(gradient, path);
            RebuildRows();
            Status.Text = $"Открыт файл «{Path.GetFileName(path)}»";
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Status.Text = "Файл градиента не открыт.";
            var message = error is JsonException ? "Выберите файл градиента в формате JSON." : error.Message;
            await Dialogs.ShowMessageAsync(this, "Не удалось открыть градиент", message);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task SaveAsync(bool saveAs = false)
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        _fileOperation = true;
        try
        {
            await WriteGradientAsync(saveAs);
        }
        finally
        {
            _fileOperation = false;
        }
    }

    private async Task<bool> WriteGradientAsync(bool saveAs)
    {
        try
        {
            var path = saveAs ? null : _session.FilePath;
            if (path is null)
            {
                var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Сохранить градиент",
                    SuggestedFileName = _session.FilePath is { } existing ? Path.GetFileName(existing) : "gradient.spektr.json",
                    DefaultExtension = "json",
                    FileTypeChoices = [GradientFileType],
                    ShowOverwritePrompt = true
                });
                if (file is null)
                    return false;

                path = file.TryGetLocalPath();
                if (path is null)
                {
                    Status.Text = "Для сохранения выберите локальную папку.";
                    return false;
                }
            }

            var snapshot = _session.Current;
            await GradientFile.SaveAsync(path, snapshot);
            _session.MarkSaved(snapshot, path);
            Status.Text = $"Сохранено в «{Path.GetFileName(path)}»";
            return true;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Status.Text = "Состояние не сохранено.";
            await Dialogs.ShowMessageAsync(this, "Не удалось сохранить градиент", error.Message);
            return false;
        }
    }

    private void CommitFocusedInput()
    {
        if (FocusManager?.GetFocusedElement() is TextBox)
            FocusManager.ClearFocus();
    }

    private async Task<bool> ResolveUnsavedAsync()
    {
        if (!_session.IsDirty)
            return true;

        var decision = await Dialogs.AskSaveAsync(this);
        return decision == SaveDecision.Discard || decision == SaveDecision.Save && await WriteGradientAsync(saveAs: false);
    }

    private async void ClosingRequested(object? sender, WindowClosingEventArgs args)
    {
        if (_allowClose)
            return;

        CommitFocusedInput();
        args.Cancel = _persist || _fileOperation || _confirmingClose || _session.IsDirty || _settingsGate.CurrentCount == 0;
        if (!args.Cancel || _fileOperation || _confirmingClose)
            return;

        _confirmingClose = true;
        try
        {
            if (!await ResolveUnsavedAsync())
                return;

            if (_persist) await SaveWorkspaceAsync(discard: _session.IsDirty);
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

    private async Task ShowExportAsync()
    {
        if (_fileOperation)
            return;

        CommitFocusedInput();
        if (_playing) TogglePlay();
        await Dialogs.ShowExportAsync(this, _session.Current, _seconds);
    }

    internal static bool IsFileProblem(Exception error) =>
        error is IOException or UnauthorizedAccessException or FormatException or JsonException or ArgumentException or InvalidDataException;
}
