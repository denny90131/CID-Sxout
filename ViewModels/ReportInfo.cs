using SubstationMonitor.Models;

namespace SubstationMonitor.ViewModels
{
    public class ReportInfo
    {
        public string Name { get; set; } = string.Empty;

        public string RptId { get; set; } = string.Empty;

        public string Dataset { get; set; } = string.Empty;

        public bool Buffered { get; set; }

        public string Type => Buffered ? "BRCB" : "URCB";

        /// <summary>CID 解析出的完整 ReportControl 資訊 (IED/LD/LN、TrgOps、DataSet 成員)</summary>
        public ReportControlInfo? Control { get; set; }

        public TriggerOptions TrgOps => Control?.TrgOps ?? TriggerOptions.None;

        public string TrgOpsText => TrgOps.ToString();

        public override string ToString()
        {
            return $"{Name} ({Type})";
        }
    }
}
