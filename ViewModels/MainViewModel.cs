using System;
using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IEC61850.Client;
using IEC61850.Common;
using Iec61850ReportManager;

namespace SubstationMonitor.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        private Iec61850ReportManager.Iec61850ReportManager? _manager;

        [ObservableProperty] private string _ip = "211.20.203.229";
        [ObservableProperty] private int _port = 102;
        // iRTU_TianYin_GSLD/LLN0.BR.DI_REAL_RCB01
        [ObservableProperty] private string _rcbRef = "iRTU_TianYin_GSLD/LLN0.BR.DI_SPS_URCB_UP01";
        [ObservableProperty] private bool _isConnected;
        [ObservableProperty] private string _statusMessage = "未連線";

        // 動態通道集合，取代原本的 AnIn1Value / AnIn2Value
        public ObservableCollection<ChannelViewModel> Channels { get; } = new();

        [RelayCommand]
        private void Connect()
        {
            if (IsConnected) return;

            try
            {
                StatusMessage = "正在建立 MMS 連線...";
                _manager = new Iec61850ReportManager.Iec61850ReportManager(Ip, Port);
                _manager.Connect();

                IsConnected = true;
                StatusMessage = "連線成功，正在掛載 Report...";

                _manager.SubscribeReport(RcbRef, OnReportReceived, intgPdMs: 5000);
                StatusMessage = "監聽中 (推播就緒)";
            }
            catch (Exception ex)
            {
                StatusMessage = $"連線失敗: {ex.Message}";
                Disconnect();
            }
        }

        [RelayCommand]
        private void Disconnect()
        {
            try { _manager?.Dispose(); }
            finally
            {
                _manager = null;
                IsConnected = false;
                StatusMessage = "連線已關閉";
            }
        }

        [RelayCommand]
        private void StopReport()
        {
            if (_manager != null && IsConnected)
            {
                bool success = _manager.UnsubscribeReport(RcbRef);
                StatusMessage = success ? "Report 已暫停" : "找不到指定的 Report";
            }
        }

        private void OnReportReceived(Report report, MmsValue dataSetValues)
        {
            if (dataSetValues == null) return;

            int count = dataSetValues.Size();
            var texts = new string[count];
            string now = DateTime.Now.ToString("HH:mm:ss.fff");

            for (int i = 0; i < count; i++)
            {
                try
                {
                    MmsValue point = dataSetValues.GetElement(i);

                    // 先掃描這個點位底下每個子元素，找出哪個是布林(DI)
                    bool foundBoolean = false;
                    for (int j = 0; j < point.Size(); j++)
                    {
                        MmsValue sub = point.GetElement(j);
                        if (sub.GetType() == MmsType.MMS_BOOLEAN)
                        {
                            texts[i] = sub.GetBoolean() ? "TRUE" : "FALSE";
                            foundBoolean = true;
                            break;
                        }
                    }

                    if (!foundBoolean)
                    {
                        // 沒有布林值，當作 AI 處理
                        // AI 結構: [instMag(struct), mag(struct), q, t]
                        float f = point.GetElement(1).GetElement(0).ToFloat();
                        texts[i] = f.ToString("F2");
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"點位[{i}] 解析錯誤: {ex.Message}");
                    texts[i] = $"錯誤:{ex.Message}";
                }
            }

            Dispatcher.UIThread.Post(() =>
            {
                for (int i = 0; i < texts.Length; i++)
                {
                    if (i >= Channels.Count)
                        Channels.Add(new ChannelViewModel(i, $"點位 {i + 1}"));

                    Channels[i].DisplayValue = texts[i];
                    Channels[i].LastUpdateTime = now;
                }
            });
        }

        public void Dispose() => Disconnect();
    }
}