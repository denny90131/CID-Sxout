using System;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CidSxout.Models;

namespace CidSxout.ViewModels
{
    public partial class ChannelViewModel : ObservableObject
    {
        // 點位在陣列/列表中的索引 (例如: 0, 1, 2...)
        public int Index { get; }

        // 畫面上自訂顯示的名稱 (例如: "點位 1" 或直接留給標題用)
        [ObservableProperty]
        private string _displayName;

        // 設備真實的點位名稱 (DA Reference，如: IED85_K651MEAS/FPRE_MMXU1.PhV.phsA.cVal.mag.f)
        [ObservableProperty]
        private string _tagName;

        // 實際測量數值 (例如: "TRUE", "220.50")
        [ObservableProperty]
        [NotifyPropertyChangedFor(nameof(HasValue))]
        private string _displayValue = NoValue;

        // 時間戳
        [ObservableProperty]
        private string _lastUpdateTime = NoValue;

        // 數值剛變化：畫面短暫高亮，由 MainViewModel 的計時器清除
        [ObservableProperty]
        private bool _isFresh;

        /// <summary>尚未收到數值時顯示的文字。</summary>
        public const string NoValue = "-";

        public bool HasValue => DisplayValue != NoValue;

        /// <summary>高亮到期時間 (UTC ticks)；0 代表沒有高亮。</summary>
        internal long FreshUntilTicks { get; private set; }

        /// <summary>CID 展開出的 DA 定義；連線後動態新增 (CID 中找不到) 的點位為 null</summary>
        public DaPoint? Point { get; }

        public string Fc => Point?.Fc ?? string.Empty;

        public string DaPath => Point?.DaPath ?? string.Empty;

        public string BType => Point?.BType ?? string.Empty;

        /// <summary>LD 名稱 (Reference 中 / 之前)，例如 IED1PROT。</summary>
        public string LdName { get; }

        /// <summary>卡片標題：LN.DO，例如 XCBR1.Pos；無 CID 定義時為 / 之後的完整路徑。</summary>
        public string Title { get; }

        /// <summary>卡片副標：LD · FC · bType。</summary>
        public string Subtitle { get; }

        // ===== Trigger Options =====
        // DA 定義 (DataTypeTemplates) 的觸發屬性
        public bool Dchg => Point?.Dchg ?? false;
        public bool Qchg => Point?.Qchg ?? false;
        public bool Dupd => Point?.Dupd ?? false;

        // RCB 的 TrgOps 也有啟用，才會真正觸發 Report
        public bool DchgActive { get; }
        public bool QchgActive { get; }
        public bool DupdActive { get; }

        public bool HasNoDaTrigger => Point is { Unresolved: false } && !Dchg && !Qchg && !Dupd;

        public ChannelViewModel(int index, string displayName, string tagName)
            : this(index, displayName, tagName, null)
        {
        }

        public ChannelViewModel(int index, string displayName, DaPoint point, TriggerOptions rcbTrgOps)
            : this(index, displayName, point.DaReference, point)
        {
            DchgActive = point.Dchg && rcbTrgOps.Dchg;
            QchgActive = point.Qchg && rcbTrgOps.Qchg;
            DupdActive = point.Dupd && rcbTrgOps.Dupd;
        }

        private ChannelViewModel(int index, string displayName, string tagName, DaPoint? point)
        {
            Index = index;
            _displayName = displayName;
            _tagName = tagName;
            Point = point;

            int slash = tagName.IndexOf('/');
            LdName = slash > 0 ? tagName[..slash] : string.Empty;
            string objectPath = slash >= 0 ? tagName[(slash + 1)..] : tagName;

            // 有 DA 路徑時標題只留 LN.DO，DA 路徑另外顯示
            string daSuffix = string.IsNullOrEmpty(point?.DaPath) ? string.Empty : "." + point.DaPath;
            Title = daSuffix.Length > 0 && objectPath.EndsWith(daSuffix, StringComparison.Ordinal)
                ? objectPath[..^daSuffix.Length]
                : objectPath;

            Subtitle = point == null
                ? (LdName.Length > 0 ? $"{LdName} · CID 未定義" : "CID 未定義")
                : string.Join(" · ", new[] { LdName, point.Fc, point.BType }.Where(s => !string.IsNullOrEmpty(s)));
        }

        /// <summary>
        /// 更新數值與時間。數值和前一次不同 (且不是第一次收到) 時才高亮，
        /// 避免 GI / 週期 Report 重送相同數值時整個畫面一起閃。回傳是否需要高亮。
        /// </summary>
        public bool Update(string value, string time, long freshUntilTicks)
        {
            bool changed = HasValue && DisplayValue != value;
            DisplayValue = value;
            LastUpdateTime = time;
            if (changed)
            {
                FreshUntilTicks = freshUntilTicks;
                IsFresh = true;
            }
            return changed;
        }

        /// <summary>清除數值 (斷線時)。</summary>
        public void ClearValue()
        {
            DisplayValue = NoValue;
            LastUpdateTime = NoValue;
            ClearFresh();
        }

        internal void ClearFresh()
        {
            FreshUntilTicks = 0;
            IsFresh = false;
        }
    }
}
