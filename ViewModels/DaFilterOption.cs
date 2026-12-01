using CommunityToolkit.Mvvm.ComponentModel;

namespace SubstationMonitor.ViewModels
{
    /// <summary>
    /// DA 快速篩選標籤 (依 DO 以下的 DA 路徑分組，例如 stVal、q、cVal.mag.f)。
    /// </summary>
    public partial class DaFilterOption : ObservableObject
    {
        public string DaPath { get; }

        public int Count { get; }

        public string Label => $"{DaPath} ({Count})";

        [ObservableProperty]
        private bool _isSelected;

        public DaFilterOption(string daPath, int count)
        {
            DaPath = daPath;
            Count = count;
        }
    }
}
