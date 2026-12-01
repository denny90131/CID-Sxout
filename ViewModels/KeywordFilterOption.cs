using CommunityToolkit.Mvvm.ComponentModel;

namespace SubstationMonitor.ViewModels
{
    /// <summary>
    /// 使用者自訂的關鍵字快速篩選標籤 (例如 MMXU1、GGIO1、phsA)。
    /// 關鍵字本身的寫法同 DA Reference 篩選：空白分隔需全部符合，支援 * 與 ? 萬用字元。
    /// </summary>
    public partial class KeywordFilterOption : ObservableObject
    {
        public string Keyword { get; }

        [ObservableProperty]
        private bool _isSelected;

        public KeywordFilterOption(string keyword)
        {
            Keyword = keyword;
        }
    }
}
