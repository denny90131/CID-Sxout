using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Platform.Storage;
using SubstationMonitor.ViewModels;
using System.Linq;

namespace SubstationMonitor.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();

        // 支援直接將 CID 檔拖曳到視窗
        AddHandler(DragDrop.DragOverEvent, OnDragOver);
        AddHandler(DragDrop.DropEvent, OnDrop);
    }

    private void OnDragOver(object? sender, DragEventArgs e)
    {
        bool canDrop = DataContext is MainViewModel { IsConnected: false }
                       && e.DataTransfer.TryGetFiles()?.Any() == true;
        e.DragEffects = canDrop ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        if (DataContext is not MainViewModel vm || vm.IsConnected)
            return;

        var path = e.DataTransfer.TryGetFiles()?.FirstOrDefault()?.TryGetLocalPath();

        if (string.IsNullOrWhiteSpace(path))
            return;

        vm.LoadCid(path);
    }

    private async void BrowseCid_Click(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(
            new FilePickerOpenOptions
            {
                Title = "選擇 IEC 61850 CID 檔案",
                AllowMultiple = false,

                FileTypeFilter =
                [
                    new FilePickerFileType("CID File")
                    {
                        Patterns = ["*.cid", "*.CID"]
                    },

                    new FilePickerFileType("SCD File")
                    {
                        Patterns = ["*.scd", "*.SCD"]
                    },

                    new FilePickerFileType("所有 XML")
                    {
                        Patterns = ["*.xml", "*.XML"]
                    }
                ]
            });

        var file = files.FirstOrDefault();

        if (file == null)
            return;

        var path = file.TryGetLocalPath();

        if (string.IsNullOrWhiteSpace(path))
            return;

        if (DataContext is MainViewModel vm)
        {
            vm.LoadCid(path);
        }
    }
}
