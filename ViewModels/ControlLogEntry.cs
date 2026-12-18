namespace CidSxout.ViewModels
{
    /// <summary>下控紀錄的一筆：時間、點位、目標值與結果。</summary>
    public sealed record ControlLogEntry(
        string Time,
        string ObjectPath,
        string Reference,
        string Target,
        bool Success,
        string Message)
    {
        public bool Failed => !Success;
    }
}
