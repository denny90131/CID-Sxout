using CommunityToolkit.Mvvm.ComponentModel;
using SubstationMonitor.Models;

namespace SubstationMonitor.ViewModels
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
        private string _displayValue = "-";

        // 時間戳
        [ObservableProperty]
        private string _lastUpdateTime = "-";

        /// <summary>CID 展開出的 DA 定義；連線後動態新增 (CID 中找不到) 的點位為 null</summary>
        public DaPoint? Point { get; }

        public string Fc => Point?.Fc ?? string.Empty;

        public string DaPath => Point?.DaPath ?? string.Empty;

        public string BType => Point?.BType ?? string.Empty;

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
        {
            Index = index;
            _displayName = displayName;
            _tagName = tagName;
        }

        public ChannelViewModel(int index, string displayName, DaPoint point, TriggerOptions rcbTrgOps)
            : this(index, displayName, point.DaReference)
        {
            Point = point;
            DchgActive = point.Dchg && rcbTrgOps.Dchg;
            QchgActive = point.Qchg && rcbTrgOps.Qchg;
            DupdActive = point.Dupd && rcbTrgOps.Dupd;
        }
    }
}
