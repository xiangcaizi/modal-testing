using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;

namespace ModalTesting.Desktop;

public partial class MainWindow
{
    public static RoutedUICommand OpenProjectCommand { get; } = new("打开工程", nameof(OpenProjectCommand), typeof(MainWindow),
        new InputGestureCollection { new KeyGesture(Key.O, ModifierKeys.Control | ModifierKeys.Alt) });
    private bool projectDialogOpen;
    private bool closeApproved;

    private async void OpenProjectSignal_Click(object sender, RoutedEventArgs e) => await viewModel.OpenProjectSignalAsync();
    private async void LocateProjectSignal_Click(object sender, RoutedEventArgs e)
    {
        if (!viewModel.CanManageProjectSignal) return;
        var dialog = new OpenFileDialog { Title = "定位同一份原始信号记录", Filter = "原始信号 (*.mtsignal)|*.mtsignal", CheckFileExists = true };
        if (dialog.ShowDialog(this) == true) await viewModel.OpenProjectSignalAsync(dialog.FileName);
    }
    private void RemoveProjectSignal_Click(object sender, RoutedEventArgs e) => viewModel.RemoveProjectSignal(message => MessageBox.Show(this, message, "移除工程记录", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes);

    private void Project_CanExecute(object sender, CanExecuteRoutedEventArgs e) =>
        e.CanExecute = !viewModel.IsBusy && !projectDialogOpen;

    private async void NewProject_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (viewModel.IsBusy || projectDialogOpen) return;
        projectDialogOpen = true;
        try { if (await ConfirmUnsavedAsync()) viewModel.NewProject(); }
        finally { projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
    }

    private async void OpenProject_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (viewModel.IsBusy || projectDialogOpen) return;
        projectDialogOpen = true;
        try
        {
            var dialog = new OpenFileDialog { Title = "打开模态测试工程", Filter = "模态测试工程 (*.mtproj)|*.mtproj",
                CheckFileExists = true, Multiselect = false };
            if (dialog.ShowDialog(this) != true || !await ConfirmUnsavedAsync()) return;
            await viewModel.OpenProjectAsync(dialog.FileName);
        }
        finally { projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
    }

    private async void SaveProject_Executed(object sender, ExecutedRoutedEventArgs e)
    {
        if (viewModel.IsBusy || projectDialogOpen) return;
        projectDialogOpen = true;
        try { await SaveProjectWithDialogAsync(e.Command == ApplicationCommands.SaveAs); }
        finally { projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
    }

    private async Task<bool> SaveProjectWithDialogAsync(bool saveAs = false)
    {
        var path = viewModel.ProjectPath;
        if (saveAs || path is null || viewModel.ProjectRequiresSaveAs)
        {
            var dialog = new SaveFileDialog { Title = "保存模态测试工程", Filter = "模态测试工程 (*.mtproj)|*.mtproj",
                DefaultExt = ".mtproj", AddExtension = true, OverwritePrompt = true,
                FileName = path is null ? "模态测试工程.mtproj" : viewModel.ProjectRequiresSaveAs
                    ? Path.GetFileNameWithoutExtension(path) + "-新版.mtproj" : Path.GetFileName(path) };
            if (path is not null) dialog.InitialDirectory = Path.GetDirectoryName(path);
            if (dialog.ShowDialog(this) != true) return false;
            path = dialog.FileName;
        }
        return await viewModel.SaveProjectAsync(path) && !viewModel.IsDirty;
    }

    private async Task<bool> ConfirmUnsavedAsync()
    {
        if (!viewModel.IsDirty) return true;
        var answer = MessageBox.Show(this, "当前工程有未保存的更改。是否先保存？\n\n“否”将放弃这些更改；“取消”返回当前工程。",
            "保存工程", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
        return answer == MessageBoxResult.No || (answer == MessageBoxResult.Yes && await SaveProjectWithDialogAsync());
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (!closeApproved)
        {
            if (viewModel.IsBusy || projectDialogOpen)
            {
                e.Cancel = true;
                if (!projectDialogOpen) MessageBox.Show(this, "当前操作尚未结束，请完成或取消操作后再关闭。", "模态测试",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else if (viewModel.IsDirty || viewModel.HasUnsavedSignalWorkspace)
            {
                e.Cancel = true;
                // Dispatch after this Closing event has returned; Close cannot be re-entered synchronously.
                Dispatcher.BeginInvoke(new Action(async () =>
                {
                    if (projectDialogOpen) return;
                    projectDialogOpen = true;
                    IsEnabled = false;
                    try
                    {
                        if (!await ConfirmUnsavedAsync()) return;
                        if (!await viewModel.FlushSignalWorkspaceAsync() && MessageBox.Show(this,
                            "信号分析草稿未能保存。是否放弃本次未保存的草稿并关闭？\n\n选择“否”返回窗口，修复存储问题后再次关闭会重试。原始记录不受影响。",
                            "草稿保存失败", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                        closeApproved = true; Close();
                    }
                    finally { IsEnabled = true; projectDialogOpen = false; CommandManager.InvalidateRequerySuggested(); }
                }));
            }
        }
        base.OnClosing(e);
    }
}
