using System;
using System.IO;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using IEC61850.Client;
using IEC61850.Common;
using Iec61850ReportManager;
using CidSxout.Models;

namespace CidSxout.ViewModels
{
    public partial class MainViewModel : ObservableObject, IDisposable
    {
        // RptEnabled max = 1 時，RCB 名稱不加編號
        private const string NoPacketSuffix = "(無編號)";

        private Iec61850ReportManager.Iec61850ReportManager? _manager;

        // 目前載入的 CID 解析結果
        private SclDocument? _scl;

        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasCid), nameof(CidFileName), nameof(CidFolder))]
        private string _cidFilePath = string.Empty;

        public bool HasCid => !string.IsNullOrEmpty(CidFilePath);

        public string CidFileName => HasCid ? Path.GetFileName(CidFilePath) : string.Empty;

        public string CidFolder => HasCid ? Path.GetDirectoryName(CidFilePath) ?? string.Empty : string.Empty;

        // 例如「IED85_K651 · SIEMENS · 7SJ82」
        [ObservableProperty] private string _cidIedSummary = string.Empty;

        // 例如「56 個 Report」
        [ObservableProperty] private string _cidReportSummary = string.Empty;

        // 例如「DataSet AI · 117 個 DA 點位」
        [ObservableProperty] private string _reportPointSummary = string.Empty;

        // 目前 Report 所屬 IED 在 CID 中設定的 IP；和輸入的 IP 不同時提示可套用
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(ShowCidIpHint))]
        private string? _cidIp;

        public bool ShowCidIpHint => !string.IsNullOrWhiteSpace(CidIp) && CidIp != Ip?.Trim();

        partial void OnIpChanged(string value) => OnPropertyChanged(nameof(ShowCidIpHint));

        // 視窗拖曳檔案經過時，CID 區塊高亮
        [ObservableProperty] private bool _isDragOver;

        [ObservableProperty]
        private ReportInfo? _selectedReport;

        public ObservableCollection<ReportInfo> Reports { get; } = new();

        [ObservableProperty] private string _ip = "172.22.0.11";
        [ObservableProperty] private int _port = 102;
        [ObservableProperty] private string _rcbRef =  string.Empty;
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle))]
        private bool _isConnected;

        // 正在連線 (背景執行中)
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsIdle))]
        private bool _isConnecting;

        // 未連線也不在連線中：此時才可修改 CID、Report、IP 等設定
        public bool IsIdle => !IsConnected && !IsConnecting;

        [ObservableProperty] private string _connectTarget = string.Empty;
        [ObservableProperty] private string _connectStage = string.Empty;
        [ObservableProperty] private int _connectElapsedSeconds;

        // 上次連線失敗或逾時的原因；開始新連線時清除
        [ObservableProperty] private string _connectError = string.Empty;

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

        // 目前生效的篩選條件數 (關鍵字輸入框、DA 快速篩選、關鍵字標籤)；篩選面板收合時仍提示有篩選
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasActiveFilter))]
        private int _activeFilterCount;

        public bool HasActiveFilter => ActiveFilterCount > 0;

        // 篩選後沒有任何點位：顯示空結果提示
        [ObservableProperty] private bool _noVisibleChannels = true;

        // 篩選面板 (DA 快速篩選、關鍵字標籤) 是否展開
        [ObservableProperty] private bool _isFilterPanelOpen = true;

        // 點位顯示方式：false = 卡片、true = 清單
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(IsCardView))]
        private bool _isListView;

        public bool IsCardView => !IsListView;

        // 樹狀導覽 (全部 → LD → LN → DO)；選取節點即篩選點位
        public ObservableCollection<PointTreeNode> PointTree { get; } = new();

        [ObservableProperty] private PointTreeNode? _selectedTreeNode;

        partial void OnSelectedTreeNodeChanged(PointTreeNode? value) => ApplyFilter();

        // 左側樹狀導覽是否展開
        [ObservableProperty] private bool _isTreeOpen = true;

        [RelayCommand]
        private void ShowCardView() => IsListView = false;

        [RelayCommand]
        private void ShowListView() => IsListView = true;

        [RelayCommand]
        private void DismissConnectError() => ConnectError = string.Empty;

        // 使用者自訂的關鍵字標籤 (會儲存到本機)；多選時任一符合即顯示，全部未選 = 不限制
        public ObservableCollection<KeywordFilterOption> KeywordFilters { get; } = new();

        // 新增關鍵字標籤的輸入框
        [ObservableProperty]
        private string _newKeyword = string.Empty;

        public MainViewModel()
        {
            foreach (var keyword in KeywordStore.Load())
            {
                if (!string.IsNullOrWhiteSpace(keyword) && FindKeyword(keyword) == null)
                    AddKeywordOption(keyword.Trim());
            }
        }

        // 當 SearchFilter 數值改變時，CommunityToolkit 會自動觸發這個方法
        partial void OnSearchFilterChanged(string value)
        {
            ApplyFilter();
        }

        // 選擇 Report 後，不需連線即依 CID 展開 DataSet 旗下所有 DA 點位
        partial void OnSelectedReportChanged(ReportInfo? value)
        {
            UpdateReportPackets(value);
            UpdateIedInfo(value);
            BuildChannels(value);
        }

        /// <summary>
        /// 連線 + 掛載 Report 的整體逾時。libiec61850 本身的連線逾時約 10 秒，
        /// 這裡再加上讀寫 RCB 的時間，避免設備沒回應時一直等。
        /// </summary>
        private const int ConnectTimeoutSeconds = 20;

        // 連線中可取消；完成或失敗後為 null
        private CancellationTokenSource? _connectCts;
        private bool _connectCancelledByUser;

        // 前一個連線的關閉工作 (在背景執行)；下次連線前先等它結束，避免 RCB 仍被舊連線佔用
        private Task _closingTask = Task.CompletedTask;

        // 每次連線遞增；舊連線遲到的 Report 不再更新畫面
        private int _connectionGeneration;

        [RelayCommand]
        private async Task ConnectAsync()
        {
            if (IsConnected || IsConnecting) return;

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

            string ip = Ip?.Trim() ?? string.Empty;
            if (ip.Length == 0)
            {
                StatusMessage = "請輸入 IED IP";
                return;
            }

            string rcbRef;
            try
            {
                // 依照「Report + 編號」組合真正的 RCB Reference
                rcbRef = BuildRcbReference();
            }
            catch (Exception ex)
            {
                StatusMessage = ex.Message;
                return;
            }

            int port = Port;
            RcbRef = rcbRef;
            int generation = ++_connectionGeneration;

            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(ConnectTimeoutSeconds));
            _connectCts = cts;
            _connectCancelledByUser = false;

            var previousClosing = _closingTask;

            ConnectTarget = $"{ip}:{port}";
            ConnectElapsedSeconds = 0;
            ConnectStage = previousClosing.IsCompleted ? "建立 MMS 連線" : "等待前一個連線結束";
            ConnectError = string.Empty;
            IsConnecting = true;
            UpdateConnectingStatus();

            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            timer.Tick += (_, _) =>
            {
                ConnectElapsedSeconds++;
                UpdateConnectingStatus();
            };
            timer.Start();

            var manager = new Iec61850ReportManager.Iec61850ReportManager(ip, port);

            // 網路 I/O 全部在背景執行緒，UI 不會卡住
            var work = Task.Run(async () =>
            {
                if (!previousClosing.IsCompleted)
                {
                    await previousClosing.ConfigureAwait(false);
                    PostConnectStage("建立 MMS 連線");
                }

                manager.Connect();

                PostConnectStage("掛載 Report");

                manager.SubscribeReport(
                    rcbRef,
                    (report, values, parsed) => OnReportReceived(report, values, parsed, generation),
                    intgPdMs: 5000);
            });

            // 從背景執行緒更新目前階段 (只更新仍在進行中的這一次連線)
            void PostConnectStage(string stage) => Dispatcher.UIThread.Post(() =>
            {
                if (IsConnecting && _connectionGeneration == generation)
                {
                    ConnectStage = stage;
                    UpdateConnectingStatus();
                }
            });

            try
            {
                var finished = await Task.WhenAny(work, Task.Delay(Timeout.Infinite, cts.Token));

                if (finished != work)
                {
                    // 逾時或使用者取消：背景工作可能還在等設備回應，結束後再釋放
                    _connectionGeneration++;
                    ReleaseInBackground(work, manager);
                    if (_connectCancelledByUser)
                    {
                        StatusMessage = "已取消連線";
                    }
                    else
                    {
                        ConnectError = $"連線逾時：{ip}:{port} 在 {ConnectTimeoutSeconds} 秒內沒有回應，請確認 IP、網路與設備狀態";
                        StatusMessage = "連線逾時";
                    }
                    return;
                }

                await work; // 有例外會在這裡拋出

                _manager = manager;
                IsConnected = true;
                StatusMessage = $"監聽中：{rcbRef}";
            }
            catch (Exception ex)
            {
                _connectionGeneration++;
                ReleaseInBackground(work, manager);
                ConnectError = DescribeError(ex, ip, port, rcbRef);
                StatusMessage = "連線失敗";
            }
            finally
            {
                timer.Stop();
                _connectCts = null;
                IsConnecting = false;
                ConnectStage = string.Empty;
            }
        }

        [RelayCommand]
        private void CancelConnect()
        {
            if (_connectCts == null) return;
            _connectCancelledByUser = true;
            _connectCts.Cancel();
        }

        [RelayCommand]
        private void Disconnect()
        {
            CloseConnection();
            StatusMessage = "連線已關閉";
        }

        private void CloseConnection()
        {
            var manager = _manager;
            _manager = null;
            _connectionGeneration++;
            IsConnected = false;

            // 關閉 RCB、中斷連線也是網路 I/O，改在背景執行
            if (manager != null)
                ReleaseInBackground(Task.CompletedTask, manager);

            // CID 展開的點位保留，只清除數值；連線期間動態新增的點位移除
            _allChannels.RemoveAll(c => c.Point == null);
            foreach (var ch in _allChannels)
            {
                ch.ClearValue();
            }
            _freshChannels.Clear();
            ApplyFilter();
        }

        private void ReleaseInBackground(Task pending, Iec61850ReportManager.Iec61850ReportManager manager)
        {
            var previous = _closingTask;
            _closingTask = Task.Run(async () =>
            {
                try { await pending.ConfigureAwait(false); } catch { /* 連線失敗的例外已在 UI 顯示 */ }
                try { await previous.ConfigureAwait(false); } catch { }

                try { manager.Dispose(); }
                catch (Exception ex) { Console.WriteLine($"[關閉連線失敗] {ex.Message}"); }
            });
        }

        private void UpdateConnectingStatus()
        {
            StatusMessage = $"正在連線 {ConnectTarget}：{ConnectStage}… {ConnectElapsedSeconds} 秒";
        }

        /// <summary>
        /// 把 libiec61850 的錯誤轉成看得懂的說明，並保留原始錯誤碼方便排查。
        /// </summary>
        private static string DescribeError(Exception ex, string ip, int port, string rcbRef)
        {
            if (ex is not IedConnectionException ice)
                return ex.Message;

            var code = ice.GetIedClientError();
            string hint = code switch
            {
                IedClientError.IED_ERROR_CONNECTION_REJECTED or IedClientError.IED_ERROR_TIMEOUT =>
                    $"無法連到 {ip}:{port}，設備沒有回應或拒絕連線，請確認 IP、Port、網路與設備狀態",
                IedClientError.IED_ERROR_CONNECTION_LOST or IedClientError.IED_ERROR_NOT_CONNECTED =>
                    "連線中斷",
                IedClientError.IED_ERROR_OBJECT_DOES_NOT_EXIST or IedClientError.IED_ERROR_OBJECT_REFERENCE_INVALID =>
                    $"設備上找不到 RCB {rcbRef}，請確認 Report 與包號",
                IedClientError.IED_ERROR_ACCESS_DENIED =>
                    $"RCB {rcbRef} 被拒絕存取，可能已被其他用戶端佔用，請換一個包號",
                _ => ice.Message
            };

            return $"{hint} [{code}]";
        }

        [RelayCommand]
        private void ClearFilter()
        {
            _suppressFilter = true;
            try
            {
                SearchFilter = string.Empty;
                SelectedTreeNode = PointTree.FirstOrDefault();
                foreach (var f in DaFilters) f.IsSelected = false;
                foreach (var k in KeywordFilters) k.IsSelected = false;
            }
            finally
            {
                _suppressFilter = false;
            }
            ApplyFilter();
        }

        [RelayCommand]
        private void AddKeyword()
        {
            string keyword = NewKeyword?.Trim() ?? string.Empty;
            if (keyword.Length == 0) return;

            // 已存在 (不分大小寫) 就直接選取，不重複新增
            var option = FindKeyword(keyword);
            if (option == null)
            {
                option = AddKeywordOption(keyword);
                SaveKeywords();
            }

            NewKeyword = string.Empty;
            option.IsSelected = true;
        }

        [RelayCommand]
        private void RemoveKeyword(KeywordFilterOption? option)
        {
            if (option == null) return;

            option.PropertyChanged -= OnFilterOptionPropertyChanged;
            KeywordFilters.Remove(option);
            SaveKeywords();

            if (option.IsSelected) ApplyFilter();
        }

        private KeywordFilterOption? FindKeyword(string keyword) =>
            KeywordFilters.FirstOrDefault(k => string.Equals(k.Keyword, keyword, StringComparison.OrdinalIgnoreCase));

        private KeywordFilterOption AddKeywordOption(string keyword)
        {
            var option = new KeywordFilterOption(keyword);
            option.PropertyChanged += OnFilterOptionPropertyChanged;
            KeywordFilters.Add(option);
            return option;
        }

        private void SaveKeywords() => KeywordStore.Save(KeywordFilters.Select(k => k.Keyword));

        // 批次調整篩選條件時暫停重算，最後只算一次
        private bool _suppressFilter;

        private void OnFilterOptionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // DaFilterOption 與 KeywordFilterOption 都有 IsSelected
            if (e.PropertyName == nameof(DaFilterOption.IsSelected))
                ApplyFilter();
        }


        [RelayCommand]
        private async Task StopReportAsync()
        {
            var manager = _manager;
            if (manager == null || !IsConnected) return;

            string rcbRef = RcbRef;
            StatusMessage = $"正在停讀 Report：{rcbRef}…";

            // 寫入 RCB 是網路 I/O，改在背景執行
            bool success = await Task.Run(() => manager.UnsubscribeReport(rcbRef));
            StatusMessage = success ? "Report 已暫停" : "找不到指定的 Report";
        }

        private void OnReportReceived(Report report, MmsValue dataSetValues, Dictionary<string, MmsValue> parsedDict, int generation)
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
                // 已斷線、逾時或改連其他設備：舊連線遲到的 Report 不更新畫面
                if (generation != _connectionGeneration) return;

                long freshUntil = DateTime.UtcNow.Ticks + FreshHighlightDuration.Ticks;
                foreach (var (channel, value, time) in matched)
                {
                    if (channel.Update(value, time, freshUntil))
                        TrackFresh(channel);
                }

                // CID 中找不到的成員：維持原本行為，動態新增點位
                bool added = false;
                foreach (var kvp in unmatched)
                {
                    var existingChannel = _allChannels.FirstOrDefault(c => c.Point == null && c.TagName == kvp.Key);

                    if (existingChannel != null)
                    {
                        if (existingChannel.Update(kvp.Value.Value, kvp.Value.Time, freshUntil))
                            TrackFresh(existingChannel);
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

            // 每個關鍵字標籤內部為 AND，標籤之間為 OR
            var keywordTags = KeywordFilters
                .Where(k => k.IsSelected)
                .Select(k => BuildKeywordMatchers(k.Keyword))
                .Where(m => m.Count > 0)
                .ToList();

            var treeNode = SelectedTreeNode;

            var filtered = _allChannels.Where(c =>
            {
                string tag = c.TagName ?? string.Empty;
                return (treeNode == null || treeNode.Matches(tag)) &&
                       (selectedPaths.Count == 0 || selectedPaths.Contains(c.DaPath)) &&
                       (keywordTags.Count == 0 || keywordTags.Any(tagMatchers => tagMatchers.All(m => m(tag)))) &&
                       matchers.All(m => m(tag));
            });

            Channels.Clear();

            foreach (var ch in filtered)
            {
                Channels.Add(ch);
            }

            FilterSummary = _allChannels.Count == 0
                ? string.Empty
                : $"顯示 {Channels.Count} / {_allChannels.Count} 個點位";

            NoVisibleChannels = Channels.Count == 0;
            ActiveFilterCount = (matchers.Count > 0 ? 1 : 0) + selectedPaths.Count + keywordTags.Count +
                                (treeNode?.Prefix != null ? 1 : 0);
        }

        // ===== 數值變化高亮 =====

        private static readonly TimeSpan FreshHighlightDuration = TimeSpan.FromSeconds(1.5);

        private readonly HashSet<ChannelViewModel> _freshChannels = new();
        private DispatcherTimer? _freshTimer;

        private void TrackFresh(ChannelViewModel channel)
        {
            _freshChannels.Add(channel);
            if (_freshTimer == null)
            {
                _freshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
                _freshTimer.Tick += (_, _) => ExpireFresh();
            }
            if (!_freshTimer.IsEnabled) _freshTimer.Start();
        }

        private void ExpireFresh()
        {
            long now = DateTime.UtcNow.Ticks;
            _freshChannels.RemoveWhere(ch =>
            {
                if (ch.FreshUntilTicks > now) return false;
                ch.ClearFresh();
                return true;
            });
            if (_freshChannels.Count == 0) _freshTimer?.Stop();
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

        private void BuildPointTree()
        {
            _suppressFilter = true;
            try
            {
                PointTree.Clear();
                SelectedTreeNode = null;
                if (_allChannels.Count > 0)
                {
                    var root = PointTreeNode.Build(_allChannels);
                    PointTree.Add(root);
                    SelectedTreeNode = root;
                }
            }
            finally
            {
                _suppressFilter = false;
            }
        }

        private void BuildDaFilters()
        {
            foreach (var f in DaFilters) f.PropertyChanged -= OnFilterOptionPropertyChanged;
            DaFilters.Clear();

            var groups = _allChannels
                .Where(c => !string.IsNullOrEmpty(c.DaPath))
                .GroupBy(c => c.DaPath, StringComparer.Ordinal)
                .OrderByDescending(g => g.Count())
                .ThenBy(g => g.Key, StringComparer.Ordinal);

            foreach (var g in groups)
            {
                var option = new DaFilterOption(g.Key, g.Count());
                option.PropertyChanged += OnFilterOptionPropertyChanged;
                DaFilters.Add(option);
            }
        }

        public void LoadCid(string filePath)
        {
            if (!IsIdle)
            {
                StatusMessage = "連線中無法更換 CID，請先斷線";
                return;
            }

            if (!File.Exists(filePath))
            {
                StatusMessage = "CID 檔案不存在";
                return;
            }

            SclDocument scl;
            try
            {
                // 先解析成功才替換目前的 CID，解析失敗時保留原本載入的內容
                scl = SclDocument.Load(filePath);
            }
            catch (Exception ex)
            {
                StatusMessage = $"CID 讀取失敗：{ex.Message}";
                return;
            }

            try
            {
                Reports.Clear();
                SelectedReport = null;
                _scl = scl;

                CidFilePath = filePath;
                CidReportSummary = scl.Ieds.Count > 1
                    ? $"{scl.EditionDisplay} · {scl.Reports.Count} 個 Report · {scl.ControlPoints.Count} 個下控點位 · 檔案內共 {scl.Ieds.Count} 個 IED"
                    : $"{scl.EditionDisplay} · {scl.Reports.Count} 個 Report · {scl.ControlPoints.Count} 個下控點位";
                RefreshControlPoints(scl);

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
                RefreshControlPoints(null);
                CidFilePath = string.Empty;

                StatusMessage = $"CID 讀取失敗：{ex.Message}";
            }
        }

        [RelayCommand]
        private void OpenCidFolder()
        {
            if (!File.Exists(CidFilePath)) return;

            try
            {
                // 開啟檔案總管並選取 CID 檔
                System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{CidFilePath}\"");
            }
            catch (Exception ex)
            {
                StatusMessage = $"無法開啟資料夾：{ex.Message}";
            }
        }

        [RelayCommand]
        private void ApplyCidIp()
        {
            if (!string.IsNullOrWhiteSpace(CidIp))
                Ip = CidIp;
        }

        // 目前 Report 所屬 IED 的資訊 (名稱、廠牌、型號) 與 CID Communication 中的 IP
        private void UpdateIedInfo(ReportInfo? report)
        {
            string? iedName = report?.Control?.IedName;
            var ied = _scl?.Ieds.FirstOrDefault(i => i.Name == iedName) ?? (_scl?.Ieds.Count == 1 ? _scl.Ieds[0] : null);

            CidIp = ied?.Ip;
            CidIedSummary = ied == null
                ? (_scl == null ? string.Empty : "找不到 IED")
                : string.Join(" · ", new[] { ied.Name, ied.Manufacturer, ied.Type }.Where(s => !string.IsNullOrWhiteSpace(s)));
        }

        private void BuildChannels(ReportInfo? report)
        {
            _allChannels.Clear();
            _freshChannels.Clear();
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
            ReportPointSummary = report == null
                ? string.Empty
                : $"DataSet {report.Dataset} · {_allChannels.Count} 個 DA 點位";
            BuildDaFilters();
            BuildPointTree();
            ApplyFilter();
            UpdateControlStatusChannel();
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

            // LD 名稱 = LDevice ldName（有設定時）或 IED name + LDevice inst，RCB 所在 LN 通常為 LLN0
            return $"{rc.LdDomain}/{rc.LnName}.{rcbType}.{rcbName}";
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
        public void Dispose()
        {
            // 程式結束時同步釋放，確保 RCB 被關閉
            _connectCts?.Cancel();
            var manager = _manager;
            _manager = null;
            try { manager?.Dispose(); }
            catch (Exception ex) { Console.WriteLine($"[關閉連線失敗] {ex.Message}"); }
        }
    }
}
