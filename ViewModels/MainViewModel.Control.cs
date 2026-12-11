using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Iec61850ReportManager;
using CidSxout.Models;

namespace CidSxout.ViewModels
{
    /// <summary>
    /// DO/AO 下控與「從設備下載 CID」。
    /// 所有 IEC 61850 連線呼叫統一經過 Iec61850ReportManager（package 2.1.0+）。
    /// </summary>
    public partial class MainViewModel
    {
        // CID 中盤點出的可下控點位 (FC=CO)
        public ObservableCollection<ControlPointInfo> ControlPoints { get; } = new();

        public bool HasControlPoints => ControlPoints.Count > 0;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsAnalogControl), nameof(IsDigitalControl))]
        private ControlPointInfo? _selectedControlPoint;

        public bool IsAnalogControl => SelectedControlPoint?.IsAnalog == true;
        public bool IsDigitalControl => SelectedControlPoint != null && !SelectedControlPoint.IsAnalog;

        // DO 目標值：true=ON/CLOSE、false=OFF/OPEN
        [ObservableProperty] private bool _controlTargetOn = true;

        // AO 目標值（文字輸入，執行前解析）
        [ObservableProperty] private string _controlAnalogValue = "0";

        [ObservableProperty] private bool _controlInterlockCheck;
        [ObservableProperty] private bool _controlSynchroCheck;
        [ObservableProperty] private bool _controlTestMode;

        // 下控確認步驟：按下「下控」先顯示確認面板，確認後才真的送出
        [ObservableProperty] private bool _isConfirmingControl;
        [ObservableProperty] private string _controlConfirmText = string.Empty;
        [ObservableProperty] private string _controlResultMessage = string.Empty;
        [ObservableProperty] private bool _isControlling;

        // 從設備下載 CID 的狀態與設備檔案清單（找不到 CID 時讓使用者手動選）
        [ObservableProperty] private bool _isDownloadingCid;
        [ObservableProperty] private string _downloadCidMessage = string.Empty;
        public ObservableCollection<IedFileEntry> DeviceFiles { get; } = new();

        [ObservableProperty] private IedFileEntry? _selectedDeviceFile;

        public bool HasDeviceFiles => DeviceFiles.Count > 0;

        private void RefreshControlPoints(SclDocument? scl)
        {
            ControlPoints.Clear();
            if (scl != null)
            {
                foreach (var point in scl.ControlPoints)
                    ControlPoints.Add(point);
            }
            SelectedControlPoint = ControlPoints.Count > 0 ? ControlPoints[0] : null;
            IsConfirmingControl = false;
            ControlResultMessage = string.Empty;
            OnPropertyChanged(nameof(HasControlPoints));
        }

        /// <summary>
        /// 輸入 IP 後透過 MMS 檔案服務從設備下載 CID，成功後自動載入解析。
        /// 找不到設定檔時列出設備檔案清單，讓使用者手動選擇下載。
        /// </summary>
        [RelayCommand]
        private async Task DownloadCidAsync()
        {
            if (IsDownloadingCid) return;
            if (!IsIdle)
            {
                StatusMessage = "連線監測中無法下載 CID，請先斷線";
                return;
            }

            string ip = Ip?.Trim() ?? string.Empty;
            if (ip.Length == 0)
            {
                StatusMessage = "請先在步驟 3 輸入設備 IP";
                return;
            }

            IsDownloadingCid = true;
            DownloadCidMessage = $"正在連線 {ip}:{Port} 尋找 CID…";
            DeviceFiles.Clear();
            OnPropertyChanged(nameof(HasDeviceFiles));

            string downloadDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CidSxout", "downloads");

            try
            {
                string cidPath = await Task.Run(() =>
                {
                    using var manager = new Iec61850ReportManager.Iec61850ReportManager(ip, Port);
                    manager.Connect();
                    return manager.DownloadConfigurationFile(downloadDir, (received, _) =>
                    {
                        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                            DownloadCidMessage = $"下載 CID 中… {received:N0} bytes");
                    });
                });

                DownloadCidMessage = $"已從設備下載 CID：{Path.GetFileName(cidPath)}";
                LoadCid(cidPath);
            }
            catch (IedConfigurationFileNotFoundException ex)
            {
                foreach (var file in ex.AvailableFiles)
                    DeviceFiles.Add(file);
                SelectedDeviceFile = DeviceFiles.Count > 0 ? DeviceFiles[0] : null;
                OnPropertyChanged(nameof(HasDeviceFiles));
                DownloadCidMessage = ex.Message;
                StatusMessage = "設備上找不到 CID 設定檔";
            }
            catch (Exception ex)
            {
                DownloadCidMessage = $"下載 CID 失敗：{ex.Message}";
                StatusMessage = "下載 CID 失敗";
            }
            finally
            {
                IsDownloadingCid = false;
            }
        }

        /// <summary>手動選擇設備上的檔案下載並載入（找不到 .cid 時的備援路徑）。</summary>
        [RelayCommand]
        private async Task DownloadSelectedDeviceFileAsync()
        {
            if (IsDownloadingCid || SelectedDeviceFile == null) return;
            string ip = Ip?.Trim() ?? string.Empty;
            if (ip.Length == 0) return;

            IsDownloadingCid = true;
            string remotePath = SelectedDeviceFile.Name;
            string downloadDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "CidSxout", "downloads");
            string localPath = Path.Combine(downloadDir, Path.GetFileName(remotePath));

            try
            {
                await Task.Run(() =>
                {
                    using var manager = new Iec61850ReportManager.Iec61850ReportManager(ip, Port);
                    manager.Connect();
                    manager.DownloadFile(remotePath, localPath);
                });
                DownloadCidMessage = $"已下載 {remotePath}";
                LoadCid(localPath);
            }
            catch (Exception ex)
            {
                DownloadCidMessage = $"下載失敗：{ex.Message}";
            }
            finally
            {
                IsDownloadingCid = false;
            }
        }

        [RelayCommand]
        private void RequestControl()
        {
            var point = SelectedControlPoint;
            if (point == null)
            {
                ControlResultMessage = "請先載入 CID 並選擇下控點位";
                return;
            }

            string target;
            if (point.IsAnalog)
            {
                if (!double.TryParse(ControlAnalogValue, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out double analog))
                {
                    ControlResultMessage = $"AO 目標值不是有效數字：{ControlAnalogValue}";
                    return;
                }
                target = analog.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                target = ControlTargetOn ? "ON / CLOSE" : "OFF / OPEN";
            }

            string checks = string.Join("、",
                new[]
                {
                    ControlInterlockCheck ? "interlock-check" : null,
                    ControlSynchroCheck ? "synchro-check" : null,
                    ControlTestMode ? "Test" : null
                }.Where(s => s != null));
            if (checks.Length == 0) checks = "無";

            ControlConfirmText =
                $"確定要下控？\n點位：{point.Reference}（{point.Cdc}）\n" +
                $"ctlModel：{point.CtlModel?.ToString() ?? "未指定"} {point.CtlModelName}\n" +
                $"目標值：{target}\nCheck/Test：{checks}\n設備：{Ip}:{Port}";
            IsConfirmingControl = true;
        }

        [RelayCommand]
        private void CancelControlConfirm() => IsConfirmingControl = false;

        [RelayCommand]
        private async Task ConfirmControlAsync()
        {
            var point = SelectedControlPoint;
            if (point == null || IsControlling) return;
            IsConfirmingControl = false;
            IsControlling = true;
            ControlResultMessage = $"下控中：{point.Reference}…";

            var options = new ControlOptions
            {
                Originator = "CID Sxout",
                TestMode = ControlTestMode,
                InterlockCheck = ControlInterlockCheck,
                SynchroCheck = ControlSynchroCheck,
                ExpectedCtlModel = point.CtlModel
            };
            bool digitalValue = ControlTargetOn;
            double analogValue = double.TryParse(ControlAnalogValue, NumberStyles.Float,
                CultureInfo.InvariantCulture, out double parsed) ? parsed : 0;
            string ip = Ip?.Trim() ?? string.Empty;
            int port = Port;
            var connectedManager = IsConnected ? _manager : null;

            try
            {
                ControlResult result = await Task.Run(() =>
                {
                    // 已連線監測時共用同一條 MMS 連線；未連線則臨時連線下控後斷開
                    if (connectedManager != null)
                    {
                        return point.IsAnalog
                            ? connectedManager.OperateAnalog(point.Reference, analogValue, options)
                            : connectedManager.OperateDigital(point.Reference, digitalValue, options);
                    }

                    using var manager = new Iec61850ReportManager.Iec61850ReportManager(ip, port);
                    manager.Connect();
                    return point.IsAnalog
                        ? manager.OperateAnalog(point.Reference, analogValue, options)
                        : manager.OperateDigital(point.Reference, digitalValue, options);
                });

                ControlResultMessage = result.Success
                    ? $"✅ {result.Message}"
                    : $"❌ [{result.Stage}] {result.Message}";
                StatusMessage = result.Success ? "下控成功" : "下控失敗";
            }
            catch (Exception ex)
            {
                ControlResultMessage = $"❌ 下控失敗：{ex.Message}";
                StatusMessage = "下控失敗";
            }
            finally
            {
                IsControlling = false;
            }
        }
    }
}
