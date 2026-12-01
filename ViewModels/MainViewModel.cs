using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IEC61850.Client;
using IEC61850.Common;
using Iec61850ReportManager;
using SubstationMonitor.Models;

namespace SubstationMonitor.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        // RptEnabled max = 1 時，RCB 名稱不加編號
        private const string NoPacketSuffix = "(無編號)";

        private Iec61850ReportManager.Iec61850ReportManager? _manager;

        // 目前載入的 CID 解析結果
        private SclDocument? _scl;

        [ObservableProperty]
        private string _cidFilePath = string.Empty;

        [ObservableProperty]
        private ReportInfo? _selectedReport;

        public ObservableCollection<ReportInfo> Reports { get; } = new();

        [ObservableProperty] private string _ip = "172.22.0.11";
        [ObservableProperty] private int _port = 102;
        [ObservableProperty] private string _rcbRef =  string.Empty;
        [ObservableProperty] private bool _isConnected;
        [ObservableProperty] private string _statusMessage = "未連線";

        [ObservableProperty]
        private string _selectedReportPacket = "01";

        public ObservableCollection<string> ReportPackets { get; } =
        new()
        {
            "01",
            "02",
            "03",
            "04",
            "05"
        };

        // 搜尋過濾關鍵字 (對應 XAML 的 SearchFilter)
        [ObservableProperty]
        private string _searchFilter = string.Empty;

        // 保留完整的原始通道資料清單，作為過濾的依據
        private readonly List<ChannelViewModel> _allChannels = new();

        // FCDA Reference (LD/LN.DO[.DA][FC]) -> 旗下 DA 點位；切換 Report 時整個替換，Report 回呼執行緒只讀取
        private Dictionary<string, List<ChannelViewModel>> _channelsByFcda = new();

        // 畫面上實際顯示的過濾後集合
        public ObservableCollection<ChannelViewModel> Channels { get; } = new();

        // DA 快速篩選標籤 (依目前 Report 的 DA 路徑分組)；全部未選 = 不限制
        public ObservableCollection<DaFilterOption> DaFilters { get; } = new();

        // 篩選結果摘要，例如「顯示 23 / 133 個點位」
        [ObservableProperty]
        private string _filterSummary = string.Empty;

        // 當 SearchFilter 數值改變時，CommunityToolkit 會自動觸發這個方法
        partial void OnSearchFilterChanged(string value)
        {
            ApplyFilter();
        }

        // 選擇 Report 後，不需連線即依 CID 展開 DataSet 旗下所有 DA 點位
        partial void OnSelectedReportChanged(ReportInfo? value)
        {
            UpdateReportPackets(value);
            BuildChannels(value);
        }

        [RelayCommand]
        private void Connect()
        {
            if (IsConnected) return;

            try
            {
                if (SelectedReport == null)
                {
                    StatusMessage = "請先選擇 Report";
                    return;
                }

                if (string.IsNullOrWhiteSpace(SelectedReportPacket))
                {
                    StatusMessage = "請先選擇 Report 編號";
                    return;
                }

                // 依照「Report + 編號」組合真正的 RCB Reference
                RcbRef = BuildRcbReference();

                StatusMessage = $"正在建立 MMS 連線...";

                _manager = new Iec61850ReportManager.Iec61850ReportManager(Ip, Port);

                _manager.Connect();

                IsConnected = true;

                StatusMessage = $"連線成功，正在掛載 Report：{RcbRef}";

                _manager.SubscribeReport(
                    RcbRef,
                    OnReportReceived,
                    intgPdMs: 5000);

                StatusMessage = $"監聽中：{RcbRef}";
            }
            catch (Exception ex)
            {
                CloseConnection();
                StatusMessage = $"連線失敗: {ex.Message}";
            }
        }

        [RelayCommand]
        private void Disconnect()
        {
            CloseConnection();
            StatusMessage = "連線已關閉";
        }

        private void CloseConnection()
        {
            try { _manager?.Dispose(); }
            finally
            {
                _manager = null;
                IsConnected = false;

                // CID 展開的點位保留，只清除數值；連線期間動態新增的點位移除
                _allChannels.RemoveAll(c => c.Point == null);
                foreach (var ch in _allChannels)
                {
                    ch.DisplayValue = "-";
                    ch.LastUpdateTime = "-";
                }
                ApplyFilter();
            }
        }

        [RelayCommand]
        private void ClearFilter()
        {
            _suppressFilter = true;
            try
            {
                SearchFilter = string.Empty;
                foreach (var f in DaFilters) f.IsSelected = false;
            }
            finally
            {
                _suppressFilter = false;
            }
            ApplyFilter();
        }

        // 批次調整篩選條件時暫停重算，最後只算一次
        private bool _suppressFilter;

        private void OnDaFilterPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DaFilterOption.IsSelected))
                ApplyFilter();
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

        private void OnReportReceived(Report report, MmsValue dataSetValues, Dictionary<string, MmsValue> parsedDict)
        {
            if (parsedDict == null || parsedDict.Count == 0) return;

            string fallbackTime = DateTime.Now.ToString("HH:mm:ss.fff");
            ulong rptTime = report.HasTimestamp() ? report.GetTimestamp() : 0;
            if (rptTime > 0)
            {
                fallbackTime = DateTimeOffset.FromUnixTimeMilliseconds((long)rptTime).LocalDateTime.ToString("HH:mm:ss.fff");
            }

            var lookup = _channelsByFcda;
            var scl = _scl;

            // MmsValue 只在回呼期間有效，必須在此執行緒先轉成字串
            var matched = new List<(ChannelViewModel Channel, string Value, string Time)>();
            var unmatched = new Dictionary<string, (string Value, string Time)>();

            foreach (var kvp in parsedDict)
            {
                string tagName = kvp.Key;
                MmsValue point = kvp.Value;
                if (point == null) continue;

                string timeValue = fallbackTime;

                try
                {
                    long tsMs = FindUtcTimeMs(point, 0);
                    if (tsMs > 0)
                    {
                        timeValue = DateTimeOffset.FromUnixTimeMilliseconds(tsMs).LocalDateTime.ToString("HH:mm:ss.fff");
                    }

                    if (lookup.TryGetValue(NormalizeFcdaReference(tagName), out var channels))
                    {
                        foreach (var ch in channels)
                        {
                            string text;
                            try
                            {
                                text = ch.Point!.Unresolved
                                    ? ExtractValueString(point)
                                    : FormatLeafValue(GetElementByPath(point, ch.Point.ElementPath), ch.Point, scl);
                            }
                            catch (Exception ex)
                            {
                                Console.WriteLine($"Tag[{ch.TagName}] 解析錯誤: {ex.Message}");
                                text = "錯誤";
                            }
                            matched.Add((ch, text, timeValue));
                        }
                    }
                    else
                    {
                        unmatched[tagName] = (ExtractValueString(point), timeValue);
                    }
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"Tag[{tagName}] 解析錯誤: {ex.Message}");
                    unmatched[tagName] = ("錯誤", timeValue);
                }
            }

            Dispatcher.UIThread.Post(() =>
            {
                foreach (var (channel, value, time) in matched)
                {
                    channel.DisplayValue = value;
                    channel.LastUpdateTime = time;
                }

                // CID 中找不到的成員：維持原本行為，動態新增點位
                bool added = false;
                foreach (var kvp in unmatched)
                {
                    var existingChannel = _allChannels.FirstOrDefault(c => c.Point == null && c.TagName == kvp.Key);

                    if (existingChannel != null)
                    {
                        existingChannel.DisplayValue = kvp.Value.Value;
                        existingChannel.LastUpdateTime = kvp.Value.Time;
                    }
                    else
                    {
                        int newIndex = _allChannels.Count;
                        _allChannels.Add(new ChannelViewModel(newIndex, $"點位 {newIndex + 1}", kvp.Key)
                        {
                            DisplayValue = kvp.Value.Value,
                            LastUpdateTime = kvp.Value.Time
                        });
                        added = true;
                    }
                }

                if (added) ApplyFilter();
            });
        }

        private void ApplyFilter()
        {
            if (_suppressFilter) return;

            var matchers = BuildKeywordMatchers(SearchFilter);
            var selectedPaths = DaFilters.Where(f => f.IsSelected).Select(f => f.DaPath).ToHashSet(StringComparer.Ordinal);

            var filtered = _allChannels.Where(c =>
                (selectedPaths.Count == 0 || selectedPaths.Contains(c.DaPath)) &&
                matchers.All(m => m(c.TagName ?? string.Empty)));

            Channels.Clear();

            foreach (var ch in filtered)
            {
                Channels.Add(ch);
            }

            FilterSummary = _allChannels.Count == 0
                ? string.Empty
                : $"顯示 {Channels.Count} / {_allChannels.Count} 個點位";
        }

        /// <summary>
        /// 關鍵字以空白分隔，全部符合才顯示 (AND)；可用 * (任意字元) 與 ? (單一字元) 萬用字元，不分大小寫。
        /// </summary>
        private static List<Func<string, bool>> BuildKeywordMatchers(string? text)
        {
            var result = new List<Func<string, bool>>();
            if (string.IsNullOrWhiteSpace(text)) return result;

            foreach (var term in text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (term.IndexOfAny(['*', '?']) < 0)
                {
                    result.Add(s => s.Contains(term, StringComparison.OrdinalIgnoreCase));
                    continue;
                }

                // 萬用字元比對的是 Reference 中的某一段，不必從頭符合
                string pattern = System.Text.RegularExpressions.Regex.Escape(term)
                    .Replace(@"\*", ".*")
                    .Replace(@"\?", ".");
                var regex = new System.Text.RegularExpressions.Regex(
                    pattern,
                    System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
                result.Add(s => regex.IsMatch(s));
            }

            return result;
        }

        private void BuildDaFilters()
        {
            foreach (var f in DaFilters) f.PropertyChanged -= OnDaFilterPropertyChanged;
            DaFilters.Clear();

            var groups = _allChannels
                .Where(c => !string.IsNullOrEmpty(c.DaPath))
                .GroupBy(c => c.DaPath, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal);

            foreach (var g in groups)
            {
                var option = new DaFilterOption(g.Key, g.Count());
                option.PropertyChanged += OnDaFilterPropertyChanged;
                DaFilters.Add(option);
            }
        }

        public void LoadCid(string filePath)
        {
            try
            {
                Reports.Clear();
                SelectedReport = null;
                _scl = null;

                if (!File.Exists(filePath))
                {
                    StatusMessage = "CID 檔案不存在";
                    return;
                }

                var scl = SclDocument.Load(filePath);
                _scl = scl;

                CidFilePath = filePath;

                foreach (var rc in scl.Reports)
                {
                    Reports.Add(new ReportInfo
                    {
                        Name = rc.Name,
                        RptId = rc.RptId,
                        Dataset = rc.DataSet,
                        Buffered = rc.Buffered,
                        Control = rc
                    });
                }

                if (Reports.Count > 0)
                {
                    // 觸發 OnSelectedReportChanged → 立即展開點位
                    // 有些 CID 會預留未綁 DataSet 的空 RCB，預設跳過它們
                    SelectedReport = Reports.FirstOrDefault(r => r.Control?.Members.Count > 0) ?? Reports[0];

                    StatusMessage =
                        $"CID 載入成功，共 {Reports.Count} 個 Report；{SelectedReport.Name} 共 {_allChannels.Count} 個 DA 點位";
                }
                else
                {
                    StatusMessage =
                        "CID 載入成功，但找不到 ReportControl";
                }
            }
            catch (Exception ex)
            {
                Reports.Clear();
                SelectedReport = null;
                _scl = null;

                StatusMessage = $"CID 讀取失敗: {ex.Message}";
            }
        }

        private void BuildChannels(ReportInfo? report)
        {
            _allChannels.Clear();
            var lookup = new Dictionary<string, List<ChannelViewModel>>();

            if (_scl != null && report?.Control != null)
            {
                foreach (var p in _scl.ExpandDataSet(report.Control))
                {
                    int index = _allChannels.Count;
                    var ch = new ChannelViewModel(index, $"點位 {index + 1}", p, report.TrgOps);
                    _allChannels.Add(ch);

                    if (!lookup.TryGetValue(p.FcdaReference, out var list))
                        lookup[p.FcdaReference] = list = new List<ChannelViewModel>();
                    list.Add(ch);
                }
            }

            _channelsByFcda = lookup;
            BuildDaFilters();
            ApplyFilter();
        }

        private void UpdateReportPackets(ReportInfo? report)
        {
            int max = report?.Control?.MaxInstances ?? 5;
            string previous = SelectedReportPacket;

            ReportPackets.Clear();
            if (max <= 1)
            {
                ReportPackets.Add(NoPacketSuffix);
            }
            else
            {
                for (int i = 1; i <= max; i++)
                    ReportPackets.Add(i.ToString("00"));
            }

            SelectedReportPacket = ReportPackets.Contains(previous) ? previous : ReportPackets[0];
        }

        private string BuildRcbReference()
        {
            if (SelectedReport == null)
                throw new InvalidOperationException("尚未選擇 Report");

            if (string.IsNullOrWhiteSpace(SelectedReport.Name))
                throw new InvalidOperationException("Report 名稱為空");

            if (string.IsNullOrWhiteSpace(SelectedReportPacket))
                throw new InvalidOperationException("尚未選擇 Report 編號");

            var rc = SelectedReport.Control
                ?? throw new InvalidOperationException("Report 缺少 CID 資訊，請重新載入 CID");

            string suffix = SelectedReportPacket == NoPacketSuffix ? string.Empty : SelectedReportPacket;
            string rcbName = $"{SelectedReport.Name}{suffix}";

            // buffered = true  → BRCB
            // buffered = false → URCB
            string rcbType = SelectedReport.Buffered ? "BR" : "RP";

            // LD 名稱 = IED name + LDevice inst，RCB 所在 LN 通常為 LLN0
            return $"{rc.IedName}{rc.LdInst}/{rc.LnName}.{rcbType}.{rcbName}";
        }

        /// <summary>
        /// 將 MMS 格式 (LD/LN$FC$DO$DA) 轉為 LD/LN.DO.DA[FC]；已是 [FC] 格式者原樣回傳。
        /// </summary>
        private static string NormalizeFcdaReference(string reference)
        {
            if (reference.EndsWith(']') || !reference.Contains('$'))
                return reference;

            int slash = reference.IndexOf('/');
            if (slash < 0) return reference;

            var parts = reference[(slash + 1)..].Split('$');
            if (parts.Length < 3) return reference;

            return $"{reference[..slash]}/{parts[0]}.{string.Join('.', parts.Skip(2))}[{parts[1]}]";
        }

        private static MmsValue? GetElementByPath(MmsValue value, int[] path)
        {
            MmsValue? current = value;
            foreach (int idx in path)
            {
                if (current == null) return null;
                var t = current.GetType();
                if ((t != MmsType.MMS_STRUCTURE && t != MmsType.MMS_ARRAY) || idx >= current.Size())
                    return null;
                current = current.GetElement(idx);
            }
            return current;
        }

        private static long FindUtcTimeMs(MmsValue value, int depth)
        {
            var t = value.GetType();
            if (t == MmsType.MMS_UTC_TIME)
                return (long)value.GetUtcTimeInMs();

            if ((t == MmsType.MMS_STRUCTURE || t == MmsType.MMS_ARRAY) && depth < 4)
            {
                for (int i = 0; i < value.Size(); i++)
                {
                    var elem = value.GetElement(i);
                    if (elem == null) continue;
                    long ms = FindUtcTimeMs(elem, depth + 1);
                    if (ms > 0) return ms;
                }
            }
            return 0;
        }

        /// <summary>
        /// 單一 DA 葉節點的數值格式化 (依 CID 的 bType 解讀)。
        /// </summary>
        private static string FormatLeafValue(MmsValue? val, DaPoint point, SclDocument? scl)
        {
            if (val == null) return "-";

            switch (val.GetType())
            {
                case MmsType.MMS_BOOLEAN:
                    return val.GetBoolean() ? "TRUE" : "FALSE";

                case MmsType.MMS_FLOAT:
                    return val.ToFloat().ToString("F2");

                case MmsType.MMS_INTEGER:
                {
                    long n = val.ToInt64();
                    string? name = scl?.GetEnumName(point.EnumType, n);
                    return name != null ? $"{name} ({n})" : n.ToString();
                }

                case MmsType.MMS_UNSIGNED:
                    return val.ToUint32().ToString();

                case MmsType.MMS_BIT_STRING:
                    return FormatBitString(val, point.BType);

                case MmsType.MMS_UTC_TIME:
                {
                    long ms = (long)val.GetUtcTimeInMs();
                    return ms > 0
                        ? DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff")
                        : "-";
                }

                case MmsType.MMS_BINARY_TIME:
                    return MmsValue.MsTimeToDateTimeOffset(val.GetBinaryTimeAsUtcMs())
                        .LocalDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff");

                case MmsType.MMS_DATA_ACCESS_ERROR:
                    return $"錯誤 ({val.GetDataAccessError()})";

                case MmsType.MMS_STRUCTURE:
                case MmsType.MMS_ARRAY:
                    return $"[{val.Size()} 個元素]";

                default:
                    return val.ToString() ?? "-";
            }
        }

        private static string FormatBitString(MmsValue val, string bType)
        {
            switch (bType)
            {
                case "Dbpos":
                    return val.BitStringToUInt32BigEndian() switch
                    {
                        0 => "intermediate",
                        1 => "off",
                        2 => "on",
                        _ => "bad"
                    };

                case "Tcmd":
                    return val.BitStringToUInt32BigEndian() switch
                    {
                        0 => "stop",
                        1 => "lower",
                        2 => "higher",
                        _ => "reserved"
                    };

                case "Quality":
                {
                    // 前 2 bit 為 validity：00 good、01 invalid、11 questionable
                    uint q = val.BitStringToUInt32();
                    bool b0 = val.GetBit(0), b1 = val.GetBit(1);
                    string validity = (b0, b1) switch
                    {
                        (false, false) => "good",
                        (false, true) => "invalid",
                        (true, true) => "questionable",
                        _ => "reserved"
                    };
                    return $"{validity} (0x{q:X4})";
                }

                default:
                    return $"0x{val.BitStringToUInt32():X}";
            }
        }

        private string ExtractValueString(MmsValue val)
        {
            if (val == null) return "-";

            switch (val.GetType())
            {
                case MmsType.MMS_BOOLEAN:
                    return val.GetBoolean() ? "TRUE" : "FALSE";

                case MmsType.MMS_FLOAT:
                    return val.ToFloat().ToString("F2");

                case MmsType.MMS_INTEGER:
                    return val.ToInt32().ToString();

                case MmsType.MMS_STRUCTURE:
                case MmsType.MMS_ARRAY:
                    for (int i = 0; i < val.Size(); i++)
                    {
                        var sub = val.GetElement(i);
                        if (sub != null && sub.GetType() == MmsType.MMS_BOOLEAN)
                        {
                            return sub.GetBoolean() ? "TRUE" : "FALSE";
                        }
                    }

                    if (val.Size() >= 2)
                    {
                        var mag = val.GetElement(1);
                        if (mag != null && (mag.GetType() == MmsType.MMS_STRUCTURE || mag.GetType() == MmsType.MMS_ARRAY))
                        {
                            var fVal = mag.GetElement(0);
                            if (fVal != null && fVal.GetType() == MmsType.MMS_FLOAT)
                            {
                                return fVal.ToFloat().ToString("F2");
                            }
                        }
                    }
                    return "-";

                default:
                    return "-";
            }
        }
        public void Dispose() => Disconnect();
    }
}
