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

        // 下控面板點位清單的搜尋關鍵字與篩選結果
        [ObservableProperty] private string _controlPointFilter = string.Empty;
        public ObservableCollection<ControlPointInfo> FilteredControlPoints { get; } = new();

        partial void OnControlPointFilterChanged(string value) => ApplyControlPointFilter();

        // 右側下控面板是否展開
        [ObservableProperty] private bool _isControlPanelOpen = true;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsAnalogControl), nameof(IsDigitalControl), nameof(HasSelectedControlPoint))]
        [NotifyCanExecuteChangedFor(nameof(RequestControlCommand))]
        private ControlPointInfo? _selectedControlPoint;

        public bool HasSelectedControlPoint => SelectedControlPoint != null;
        public bool IsAnalogControl => SelectedControlPoint?.IsAnalog == true;
        public bool IsDigitalControl => SelectedControlPoint != null && !SelectedControlPoint.IsAnalog;

        partial void OnSelectedControlPointChanged(ControlPointInfo? value)
        {
            IsConfirmingControl = false;
            _pendingControl = null;
            UpdateControlStatusChannel();
        }

        // 目前 Report 中對應此下控點位的狀態值（stVal / mxVal.f 等），讓使用者下控前後直接看到狀態
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasControlStatus))]
        private ChannelViewModel? _controlStatusChannel;

        public bool HasControlStatus => ControlStatusChannel != null;

        // DO 目標值：true=ON/CLOSE、false=OFF/OPEN
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ControlTargetOff))]
        private bool _controlTargetOn = true;

        public bool ControlTargetOff => !ControlTargetOn;

        [RelayCommand]
        private void SetControlTargetOn() => ControlTargetOn = true;

        [RelayCommand]
        private void SetControlTargetOff() => ControlTargetOn = false;

        // AO 目標值（文字輸入，執行前解析）
        [ObservableProperty] private string _controlAnalogValue = "0";

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ControlOptionsSummary), nameof(HasControlOptions))]
        private bool _controlInterlockCheck;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ControlOptionsSummary), nameof(HasControlOptions))]
        private bool _controlSynchroCheck;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ControlOptionsSummary), nameof(HasControlOptions))]
        private bool _controlTestMode;

        public bool HasControlOptions => ControlInterlockCheck || ControlSynchroCheck || ControlTestMode;

        // 進階選項收合時也要看得到目前勾了哪些
        public string ControlOptionsSummary
        {
            get
            {
                string checks = string.Join("、",
                    new[]
                    {
                        ControlInterlockCheck ? "interlock-check" : null,
                        ControlSynchroCheck ? "synchro-check" : null,
                        ControlTestMode ? "Test" : null
                    }.Where(s => s != null));
                return checks.Length == 0 ? "無" : checks;
            }
        }

        // 下控確認步驟：按下「下控」先顯示確認視窗，確認後才真的送出
        [ObservableProperty] private bool _isConfirmingControl;

        // 確認視窗的各欄位
        [ObservableProperty] private string _confirmPointText = string.Empty;
        [ObservableProperty] private string _confirmTargetText = string.Empty;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ConfirmTargetIsOff))]
        private bool _confirmTargetIsOn;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ConfirmTargetIsOff))]
        private bool _confirmIsAnalog;

        public bool ConfirmTargetIsOff => !ConfirmIsAnalog && !ConfirmTargetIsOn;

        [RelayCommand]
        private void HideControlPanel() => IsControlPanelOpen = false;
        [ObservableProperty] private string _confirmModelText = string.Empty;
        [ObservableProperty] private string _confirmChecksText = string.Empty;
        [ObservableProperty] private string _confirmDeviceText = string.Empty;

        // 最近一次下控結果；null = 尚未下控
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasControlResult), nameof(ControlResultIsFailure), nameof(ControlResultIsSuccess))]
        private bool? _controlResultSuccess;

        public bool HasControlResult => ControlResultSuccess.HasValue;
        public bool ControlResultIsSuccess => ControlResultSuccess == true;
        public bool ControlResultIsFailure => ControlResultSuccess == false;

        [ObservableProperty] private string _controlResultMessage = string.Empty;

        [ObservableProperty]
        [NotifyCanExecuteChangedFor(nameof(RequestControlCommand))]
        private bool _isControlling;

        // 本次執行期間的下控紀錄（新的在最上面）
        public ObservableCollection<ControlLogEntry> ControlLog { get; } = new();

        public bool HasControlLog => ControlLog.Count > 0;

        private const int MaxControlLogEntries = 50;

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
            ControlPointFilter = string.Empty;
            ApplyControlPointFilter();
            SelectedControlPoint = ControlPoints.Count > 0 ? ControlPoints[0] : null;
            IsConfirmingControl = false;
            ControlResultMessage = string.Empty;
            ControlResultSuccess = null;
            OnPropertyChanged(nameof(HasControlPoints));
        }

        private void ApplyControlPointFilter()
        {
            var matchers = BuildKeywordMatchers(ControlPointFilter);
            var selected = SelectedControlPoint;

            FilteredControlPoints.Clear();
            foreach (var point in ControlPoints.Where(p => matchers.All(m => m(p.Reference))))
                FilteredControlPoints.Add(point);

            // 清單重建會讓 ListBox 清掉選取；仍在結果中就選回來，避免使用者搜尋時選取跳掉
            if (selected != null && FilteredControlPoints.Contains(selected))
                SelectedControlPoint = selected;
        }

        /// <summary>
        /// 在目前 Report 的點位中找出此下控點位的狀態值：
        /// 依序找 stVal、mxVal.f、valWTr.posVal，最後退回同一 DO 下 FC=ST/MX 的第一個 DA。
        /// </summary>
        private void UpdateControlStatusChannel()
        {
            var point = SelectedControlPoint;
            if (point == null)
            {
                ControlStatusChannel = null;
                return;
            }

            string prefix = point.Reference + ".";
            var candidates = _allChannels.Where(c => c.TagName.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            ControlStatusChannel =
                candidates.FirstOrDefault(c => c.TagName == prefix + "stVal") ??
                candidates.FirstOrDefault(c => c.TagName == prefix + "mxVal.f") ??
                candidates.FirstOrDefault(c => c.TagName == prefix + "valWTr.posVal") ??
                candidates.FirstOrDefault(c => c.Fc is "ST" or "MX");
        }

        [RelayCommand]
        private void ClearDeviceFiles()
        {
            DeviceFiles.Clear();
            SelectedDeviceFile = null;
            OnPropertyChanged(nameof(HasDeviceFiles));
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

        // 按下「下控」時的參數快照：確認視窗顯示的內容就是實際送出的內容，
        // 確認期間改動選取或目標值都不影響這一次下控
        private sealed record PendingControl(
            ControlPointInfo Point, bool DigitalValue, double AnalogValue, string TargetText, ControlOptions Options);

        private PendingControl? _pendingControl;

        private bool CanRequestControl() => SelectedControlPoint != null && !IsControlling;

        [RelayCommand(CanExecute = nameof(CanRequestControl))]
        private void RequestControl()
        {
            var point = SelectedControlPoint;
            if (point == null)
            {
                SetControlResult(false, "請先載入 CID 並選擇下控點位");
                return;
            }

            double analog = 0;
            string target;
            if (point.IsAnalog)
            {
                if (!double.TryParse(ControlAnalogValue, NumberStyles.Float,
                        CultureInfo.InvariantCulture, out analog))
                {
                    SetControlResult(false, $"AO 目標值不是有效數字：{ControlAnalogValue}");
                    return;
                }
                target = analog.ToString(CultureInfo.InvariantCulture);
            }
            else
            {
                target = ControlTargetOn ? "合 ON / CLOSE" : "分 OFF / OPEN";
            }

            _pendingControl = new PendingControl(point, ControlTargetOn, analog, target, new ControlOptions
            {
                Originator = "CID Sxout",
                TestMode = ControlTestMode,
                InterlockCheck = ControlInterlockCheck,
                SynchroCheck = ControlSynchroCheck,
                ExpectedCtlModel = point.CtlModel
            });

            ConfirmPointText = point.Reference;
            ConfirmTargetText = target;
            ConfirmTargetIsOn = !point.IsAnalog && ControlTargetOn;
            ConfirmIsAnalog = point.IsAnalog;
            ConfirmModelText = $"{point.Cdc} · ctlModel {point.CtlModel?.ToString() ?? "未指定"} {point.CtlModelName}";
            ConfirmChecksText = ControlOptionsSummary;
            ConfirmDeviceText = IsConnected
                ? $"{Ip?.Trim()}:{Port}（使用目前的監測連線）"
                : $"{Ip?.Trim()}:{Port}（臨時連線，下控後斷開）";
            IsConfirmingControl = true;
        }

        [RelayCommand]
        private void CancelControlConfirm()
        {
            IsConfirmingControl = false;
            _pendingControl = null;
        }

        [RelayCommand]
        private async Task ConfirmControlAsync()
        {
            var pending = _pendingControl;
            if (pending == null || IsControlling) return;
            _pendingControl = null;
            IsConfirmingControl = false;

            var point = pending.Point;
            IsControlling = true;
            ControlResultSuccess = null;
            ControlResultMessage = $"下控中：{point.Reference}…";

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
                            ? connectedManager.OperateAnalog(point.Reference, pending.AnalogValue, pending.Options)
                            : connectedManager.OperateDigital(point.Reference, pending.DigitalValue, pending.Options);
                    }

                    using var manager = new Iec61850ReportManager.Iec61850ReportManager(ip, port);
                    manager.Connect();
                    return point.IsAnalog
                        ? manager.OperateAnalog(point.Reference, pending.AnalogValue, pending.Options)
                        : manager.OperateDigital(point.Reference, pending.DigitalValue, pending.Options);
                });

                string message = result.Success ? result.Message : $"[{result.Stage}] {result.Message}";
                SetControlResult(result.Success, message, pending);
                StatusMessage = result.Success ? "下控成功" : "下控失敗";
            }
            catch (Exception ex)
            {
                SetControlResult(false, $"下控失敗：{ex.Message}", pending);
                StatusMessage = "下控失敗";
            }
            finally
            {
                IsControlling = false;
            }
        }

        private void SetControlResult(bool success, string message, PendingControl? pending = null)
        {
            ControlResultSuccess = success;
            ControlResultMessage = message;

            if (pending == null) return;

            ControlLog.Insert(0, new ControlLogEntry(
                DateTime.Now.ToString("HH:mm:ss"), pending.Point.ObjectPath, pending.Point.Reference,
                pending.TargetText, success, message));
            while (ControlLog.Count > MaxControlLogEntries)
                ControlLog.RemoveAt(ControlLog.Count - 1);
            OnPropertyChanged(nameof(HasControlLog));
        }

        [RelayCommand]
        private void ClearControlLog()
        {
            ControlLog.Clear();
            OnPropertyChanged(nameof(HasControlLog));
        }
    }
}
