using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using CidSxout.ViewModels;
using CidSxout.Views;

namespace CidSxout;

public partial class App : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var viewModel = new MainViewModel();

            desktop.MainWindow = new MainWindow
            {
                DataContext = viewModel,
            };

            // 關閉程式時釋放連線，讓 IED 上的 RCB 被關閉
            desktop.Exit += (_, _) => viewModel.Dispose();

            // 以參數傳入 CID 路徑時直接載入（把檔案拖到程式圖示上、或「開啟方式」選本程式）
            if (desktop.Args is { Length: > 0 } args && System.IO.File.Exists(args[0]))
                viewModel.LoadCid(args[0]);
        }

        base.OnFrameworkInitializationCompleted();
    }
}