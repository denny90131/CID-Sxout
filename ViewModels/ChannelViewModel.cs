using CommunityToolkit.Mvvm.ComponentModel;

namespace SubstationMonitor.ViewModels
{
    public partial class ChannelViewModel : ObservableObject
    {
        public int Index { get; }

        [ObservableProperty]
        private string _displayName;

        [ObservableProperty]
        private string _displayValue;

        [ObservableProperty]
        private string _lastUpdateTime = "-";

        public ChannelViewModel(int index, string displayName)
        {
            Index = index;
            DisplayName = displayName;
        }
    }
}