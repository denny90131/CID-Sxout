using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace CidSxout.Models
{
    /// <summary>
    /// ReportControl 的觸發條件 (SCL &lt;TrgOps&gt;)。
    /// </summary>
    public sealed record TriggerOptions(bool Dchg, bool Qchg, bool Dupd, bool Period, bool Gi)
    {
        public static readonly TriggerOptions None = new(false, false, false, false, false);

        public override string ToString()
        {
            var list = new List<string>();
            if (Dchg) list.Add("dchg");
            if (Qchg) list.Add("qchg");
            if (Dupd) list.Add("dupd");
            if (Period) list.Add("period");
            if (Gi) list.Add("gi");
            return list.Count == 0 ? "無" : string.Join(" · ", list);
        }
    }

    /// <summary>
    /// DataSet 內的一個 FCDA 成員。
    /// </summary>
    public sealed record FcdaInfo(
        string LdInst,
        string Prefix,
        string LnClass,
        string LnInst,
        string DoName,
        string DaName,
        string Fc);

    /// <summary>
    /// 由 FCDA 展開後的單一 DA (葉節點) 點位。
    /// </summary>
    public sealed class DaPoint
    {
        /// <summary>DataSet 成員的 Reference，格式同 libiec61850 GetDataSetDirectory：LD/LN.DO[.DA][FC]</summary>
        public required string FcdaReference { get; init; }

        /// <summary>DA Reference：LD/LN.DO.DA (不含 FC)</summary>
        public required string DaReference { get; init; }

        /// <summary>DO 以下的 DA 路徑 (例如 stVal、q、cVal.mag.f)，供快速篩選；型別無法解析時為空字串</summary>
        public string DaPath { get; internal set; } = string.Empty;

        public required string Fc { get; init; }

        public required string BType { get; init; }

        /// <summary>bType = Enum 時對應的 EnumType id</summary>
        public string? EnumType { get; init; }

        /// <summary>此 DA 在 FCDA MmsValue 結構中的元素索引路徑；空陣列代表 FCDA 本身即為此值。</summary>
        public required int[] ElementPath { get; init; }

        /// <summary>DA 定義 (DataTypeTemplates) 上的觸發屬性</summary>
        public bool Dchg { get; init; }
        public bool Qchg { get; init; }
        public bool Dupd { get; init; }

        /// <summary>DataTypeTemplates 找不到型別時，以整個 FCDA 當作單一點位</summary>
        public bool Unresolved { get; init; }
    }

    public sealed class ReportControlInfo
    {
        public required string IedName { get; init; }
        public required string LdInst { get; init; }
        /// <summary>MMS domain 名稱：LDevice 有 ldName 時用 ldName，否則為 IED name + inst。</summary>
        public required string LdDomain { get; init; }
        public required string LnName { get; init; }
        public required string Name { get; init; }
        public required string RptId { get; init; }
        public required string DataSet { get; init; }
        public required bool Buffered { get; init; }
        public required int MaxInstances { get; init; }
        public required TriggerOptions TrgOps { get; init; }
        public required IReadOnlyList<FcdaInfo> Members { get; init; }
    }

    /// <summary>
    /// IED 基本資訊；Ip 取自 Communication 區段的 ConnectedAP (找不到為 null)。
    /// </summary>
    public sealed record IedInfo(string Name, string Manufacturer, string Type, string? Ip);

    /// <summary>SCL 檔案的 IEC 61850-6 edition。</summary>
    public enum SclEdition
    {
        Unknown,
        Edition1,
        Edition2,
        Edition21,
        Edition22
    }

    /// <summary>
    /// 可下控的 DO (FC=CO)：DO 數位輸出 (SPC/DPC) 或 AO 類比設定值 (APC/INC)。
    /// CtlModel: 0=status-only、1=direct-with-normal-security、2=sbo-with-normal-security、
    /// 3=direct-with-enhanced-security、4=sbo-with-enhanced-security；CID 未指定時為 null。
    /// </summary>
    public sealed record ControlPointInfo(
        string IedName,
        string LdInst,
        string LnName,
        string DoName,
        string Reference,
        string Cdc,
        int? CtlModel)
    {
        public bool IsAnalog => Cdc is "APC" or "INC" or "ISC";
        public bool RequiresSbo => CtlModel is 2 or 4;
        public bool EnhancedSecurity => CtlModel is 3 or 4;
        public string CtlModelName => CtlModel switch
        {
            0 => "status-only",
            1 => "direct-with-normal-security",
            2 => "sbo-with-normal-security",
            3 => "direct-with-enhanced-security",
            4 => "sbo-with-enhanced-security",
            _ => "未指定"
        };

        /// <summary>LN.DO，例如 XCBR1.Pos（清單標題用）。</summary>
        public string ObjectPath => $"{LnName}.{DoName}";

        /// <summary>LD 的 MMS domain 名稱（Reference 中 / 之前）。</summary>
        public string LdDomain => Reference[..Math.Max(0, Reference.IndexOf('/'))];

        /// <summary>下控流程簡稱：直接 / SBO，加強安全時附註。</summary>
        public string ModeShort => CtlModel switch
        {
            1 => "直接",
            2 => "SBO",
            3 => "直接 · 加強",
            4 => "SBO · 加強",
            _ => "ctlModel 未指定"
        };
    }

    /// <summary>
    /// 離線解析 CID/SCD：ReportControl、DataSet 與 DataTypeTemplates，
    /// 不需連線即可展開出所有 DA 點位。
    /// </summary>
    public sealed class SclDocument
    {
        private sealed record DaDef(string Name, string Fc, string BType, string? Type, int Count, bool Dchg, bool Qchg, bool Dupd);
        private sealed record DoChild(string Name, bool IsSdo, string? Type, DaDef? Da);
        private sealed record BdaDef(string Name, string BType, string? Type, int Count);

        private readonly Dictionary<string, Dictionary<string, string>> _lnTypeDos = new();   // LNodeType id -> DO name -> DOType id
        private readonly Dictionary<string, List<DoChild>> _doTypes = new();                 // DOType id -> children (依 XML 順序)
        private readonly Dictionary<string, List<BdaDef>> _daTypes = new();                  // DAType id -> BDA
        private readonly Dictionary<string, Dictionary<int, string>> _enumTypes = new();     // EnumType id -> ord -> 名稱
        private readonly Dictionary<string, string> _lnTypeByKey = new();                    // "IED|LD|LN" -> lnType
        private readonly Dictionary<string, string> _doTypeCdc = new();                      // DOType id -> cdc
        private readonly Dictionary<string, int> _doTypeCtlModel = new();                    // DOType id -> ctlModel 預設值
        private readonly Dictionary<string, string> _ldDomainByKey = new();                  // "IED|LD" -> MMS domain 名稱

        public List<ReportControlInfo> Reports { get; } = new();

        public List<IedInfo> Ieds { get; } = new();

        public List<ControlPointInfo> ControlPoints { get; } = new();

        /// <summary>由 SCL 根元素 version/revision 判定的 edition。</summary>
        public SclEdition Edition { get; private set; } = SclEdition.Unknown;

        public string EditionDisplay => Edition switch
        {
            SclEdition.Edition1 => "ED1 (SCL 2003)",
            SclEdition.Edition2 => "ED2 (SCL 2007A)",
            SclEdition.Edition21 => "ED2.1 (SCL 2007B)",
            SclEdition.Edition22 => "ED2.2 (SCL 2007C)",
            _ => "未知 edition"
        };

        public static SclDocument Load(string filePath) => new(XDocument.Load(filePath));

        private SclDocument(XDocument doc)
        {
            var root = doc.Root ?? throw new InvalidOperationException("SCL 檔案內容為空");
            Edition = DetectEdition(root);

            var templates = Child(root, "DataTypeTemplates");
            if (templates != null) ParseTemplates(templates);

            // Communication：iedName -> 第一個 IP
            var ipByIed = new Dictionary<string, string>();
            foreach (var cap in root.Descendants().Where(e => e.Name.LocalName == "ConnectedAP"))
            {
                string capIed = Attr(cap, "iedName");
                var ip = Child(cap, "Address")?.Elements()
                    .FirstOrDefault(p => p.Name.LocalName == "P" && Attr(p, "type") == "IP")?.Value.Trim();
                if (!string.IsNullOrEmpty(capIed) && !string.IsNullOrEmpty(ip) && !ipByIed.ContainsKey(capIed))
                    ipByIed[capIed] = ip;
            }

            foreach (var ied in Children(root, "IED"))
            {
                string iedName = Attr(ied, "name");
                Ieds.Add(new IedInfo(iedName, Attr(ied, "manufacturer"), Attr(ied, "type"),
                    ipByIed.TryGetValue(iedName, out var iedIp) ? iedIp : null));
                foreach (var ld in ied.Descendants().Where(e => e.Name.LocalName == "LDevice"))
                {
                    string ldInst = Attr(ld, "inst");
                    // Ed2 起 LDevice 可用 ldName 指定 functional naming，此時 MMS domain 即為 ldName
                    string ldName = Attr(ld, "ldName").Trim();
                    _ldDomainByKey[$"{iedName}|{ldInst}"] = ldName.Length > 0 ? ldName : iedName + ldInst;
                    foreach (var ln in ld.Elements().Where(e => e.Name.LocalName is "LN0" or "LN"))
                    {
                        string lnName = LnName(Attr(ln, "prefix"), Attr(ln, "lnClass"), Attr(ln, "inst"));
                        _lnTypeByKey[$"{iedName}|{ldInst}|{lnName}"] = Attr(ln, "lnType");
                    }
                }

                foreach (var ld in ied.Descendants().Where(e => e.Name.LocalName == "LDevice"))
                {
                    string ldInst = Attr(ld, "inst");
                    foreach (var ln in ld.Elements().Where(e => e.Name.LocalName is "LN0" or "LN"))
                    {
                        string lnName = LnName(Attr(ln, "prefix"), Attr(ln, "lnClass"), Attr(ln, "inst"));
                        CollectControlPoints(iedName, ldInst, lnName, ln);

                        var dataSets = Children(ln, "DataSet").ToDictionary(d => Attr(d, "name"), d => d);

                        foreach (var rc in Children(ln, "ReportControl"))
                        {
                            string name = Attr(rc, "name");
                            if (string.IsNullOrWhiteSpace(name)) continue;

                            string dsName = Attr(rc, "datSet");
                            var members = dataSets.TryGetValue(dsName, out var ds)
                                ? Children(ds, "FCDA").Select(f => new FcdaInfo(
                                    // ED1 的 FCDA 常省略 ldInst，代表與 DataSet 所在的 LD 相同
                                    string.IsNullOrEmpty(Attr(f, "ldInst")) ? ldInst : Attr(f, "ldInst"),
                                    Attr(f, "prefix"), Attr(f, "lnClass"),
                                    Attr(f, "lnInst"), Attr(f, "doName"), Attr(f, "daName"), Attr(f, "fc"))).ToList()
                                : new List<FcdaInfo>();

                            var trg = Child(rc, "TrgOps");
                            var trgOps = trg == null
                                ? TriggerOptions.None
                                : new TriggerOptions(Bool(trg, "dchg"), Bool(trg, "qchg"), Bool(trg, "dupd"), Bool(trg, "period"), Bool(trg, "gi"));

                            int max = int.TryParse(Child(rc, "RptEnabled")?.Attribute("max")?.Value, out var m) && m > 0 ? m : 1;

                            Reports.Add(new ReportControlInfo
                            {
                                IedName = iedName,
                                LdInst = ldInst,
                                LdDomain = LdDomain(iedName, ldInst),
                                LnName = lnName,
                                Name = name,
                                RptId = Attr(rc, "rptID"),
                                DataSet = dsName,
                                Buffered = Bool(rc, "buffered"),
                                MaxInstances = max,
                                TrgOps = trgOps,
                                Members = members
                            });
                        }
                    }
                }
            }
        }

        /// <summary>
        /// 將 Report 的 DataSet 成員全部展開為 DA 點位。
        /// </summary>
        public List<DaPoint> ExpandDataSet(ReportControlInfo report)
        {
            var result = new List<DaPoint>();
            foreach (var fcda in report.Members)
            {
                result.AddRange(ExpandFcda(report.IedName, fcda));
            }
            return result;
        }

        /// <summary>bType = Enum 時，將數值轉為 EnumType 名稱。</summary>
        public string? GetEnumName(string? enumType, long ord)
        {
            if (enumType != null && _enumTypes.TryGetValue(enumType, out var map) && map.TryGetValue((int)ord, out var name))
                return name;
            return null;
        }

        private IEnumerable<DaPoint> ExpandFcda(string iedName, FcdaInfo f)
        {
            string lnName = LnName(f.Prefix, f.LnClass, f.LnInst);
            string domain = LdDomain(iedName, f.LdInst);
            string objRef = $"{domain}/{lnName}.{f.DoName}" + (string.IsNullOrEmpty(f.DaName) ? "" : "." + f.DaName);
            string fcdaRef = $"{objRef}[{f.Fc}]";

            var points = new List<DaPoint>();
            if (TryExpand(iedName, f, lnName, objRef, fcdaRef, points))
            {
                string doRef = $"{domain}/{lnName}.{f.DoName}.";
                foreach (var p in points)
                {
                    if (p.DaReference.StartsWith(doRef, StringComparison.Ordinal))
                        p.DaPath = p.DaReference[doRef.Length..];
                }
                return points;
            }

            // 型別無法解析：退回以 FCDA 本身當作一個點位
            return new[]
            {
                new DaPoint
                {
                    FcdaReference = fcdaRef,
                    DaReference = objRef,
                    Fc = f.Fc,
                    BType = "?",
                    ElementPath = Array.Empty<int>(),
                    Unresolved = true
                }
            };
        }

        private bool TryExpand(string iedName, FcdaInfo f, string lnName, string objRef, string fcdaRef, List<DaPoint> points)
        {
            if (!_lnTypeByKey.TryGetValue($"{iedName}|{f.LdInst}|{lnName}", out var lnType)) return false;
            if (!_lnTypeDos.TryGetValue(lnType, out var dos)) return false;

            // doName 可能含 SDO，如 "PhV.phsA"
            var doSegs = f.DoName.Split('.');
            if (!dos.TryGetValue(doSegs[0], out var doTypeId)) return false;
            for (int i = 1; i < doSegs.Length; i++)
            {
                if (!_doTypes.TryGetValue(doTypeId, out var children)) return false;
                var sdo = children.FirstOrDefault(c => c.IsSdo && c.Name == doSegs[i]);
                if (sdo?.Type == null) return false;
                doTypeId = sdo.Type;
            }

            if (string.IsNullOrEmpty(f.DaName))
            {
                EnumerateDoType(doTypeId, f.Fc, objRef, fcdaRef, new List<int>(), points);
                return points.Count > 0;
            }

            // FCDA 指到 DA 層級 (例如 daName="stVal" 或 "mag.f")
            if (!_doTypes.TryGetValue(doTypeId, out var doChildren)) return false;
            var daSegs = f.DaName.Split('.');
            var da = doChildren.FirstOrDefault(c => !c.IsSdo && c.Name == daSegs[0])?.Da;
            if (da == null) return false;

            string bType = da.BType;
            string? type = da.Type;
            int count = da.Count;
            for (int i = 1; i < daSegs.Length; i++)
            {
                if (type == null || !_daTypes.TryGetValue(type, out var bdas)) return false;
                var bda = bdas.FirstOrDefault(b => b.Name == daSegs[i]);
                if (bda == null) return false;
                bType = bda.BType;
                type = bda.Type;
                count = bda.Count;
            }

            EmitDa(bType, type, count, objRef, fcdaRef, f.Fc, new List<int>(), da, points);
            return points.Count > 0;
        }

        private void EnumerateDoType(string doTypeId, string fc, string refPrefix, string fcdaRef, List<int> path, List<DaPoint> points)
        {
            if (!_doTypes.TryGetValue(doTypeId, out var children)) return;

            // MMS 的 FC 結構只包含該 FC 的 DA (以及含有該 FC 的 SDO)，順序同 DOType 定義
            int idx = 0;
            foreach (var c in children)
            {
                if (c.IsSdo)
                {
                    if (c.Type == null || !DoTypeHasFc(c.Type, fc, 0)) continue;
                    EnumerateDoType(c.Type, fc, $"{refPrefix}.{c.Name}", fcdaRef, Append(path, idx), points);
                    idx++;
                }
                else if (c.Da != null && c.Da.Fc == fc)
                {
                    EmitDa(c.Da.BType, c.Da.Type, c.Da.Count, $"{refPrefix}.{c.Name}", fcdaRef, fc, Append(path, idx), c.Da, points);
                    idx++;
                }
            }
        }

        private void EmitDa(string bType, string? type, int count, string daRef, string fcdaRef, string fc, List<int> path, DaDef trg, List<DaPoint> points)
        {
            if (count == 0 && bType == "Struct" && type != null && _daTypes.TryGetValue(type, out var bdas))
            {
                for (int i = 0; i < bdas.Count; i++)
                {
                    var b = bdas[i];
                    EmitDa(b.BType, b.Type, b.Count, $"{daRef}.{b.Name}", fcdaRef, fc, Append(path, i), trg, points);
                }
                return;
            }

            points.Add(new DaPoint
            {
                FcdaReference = fcdaRef,
                DaReference = daRef,
                Fc = fc,
                BType = count > 0 ? $"{bType}[{count}]" : bType,
                EnumType = bType == "Enum" && count == 0 ? type : null,
                ElementPath = path.ToArray(),
                Dchg = trg.Dchg,
                Qchg = trg.Qchg,
                Dupd = trg.Dupd
            });
        }

        private bool DoTypeHasFc(string doTypeId, string fc, int depth)
        {
            if (depth > 16 || !_doTypes.TryGetValue(doTypeId, out var children)) return false;
            return children.Any(c => c.IsSdo
                ? c.Type != null && DoTypeHasFc(c.Type, fc, depth + 1)
                : c.Da?.Fc == fc);
        }

        private void ParseTemplates(XElement templates)
        {
            foreach (var t in Children(templates, "LNodeType"))
            {
                var dos = new Dictionary<string, string>();
                foreach (var d in Children(t, "DO"))
                    dos[Attr(d, "name")] = Attr(d, "type");
                _lnTypeDos[Attr(t, "id")] = dos;
            }

            foreach (var t in Children(templates, "DOType"))
            {
                string doTypeId = Attr(t, "id");
                _doTypeCdc[doTypeId] = Attr(t, "cdc");
                var list = new List<DoChild>();
                foreach (var e in t.Elements())
                {
                    if (e.Name.LocalName == "SDO")
                    {
                        list.Add(new DoChild(Attr(e, "name"), true, Attr(e, "type"), null));
                    }
                    else if (e.Name.LocalName == "DA")
                    {
                        var da = new DaDef(
                            Attr(e, "name"), Attr(e, "fc"), Attr(e, "bType"), NullIfEmpty(Attr(e, "type")),
                            int.TryParse(Attr(e, "count"), out var c) ? c : 0,
                            Bool(e, "dchg"), Bool(e, "qchg"), Bool(e, "dupd"));
                        list.Add(new DoChild(da.Name, false, da.Type, da));
                        if (da.Name == "ctlModel")
                        {
                            var val = Child(e, "Val")?.Value.Trim();
                            if (ParseCtlModel(val) is int ctlModel)
                                _doTypeCtlModel[doTypeId] = ctlModel;
                        }
                    }
                }
                _doTypes[Attr(t, "id")] = list;
            }

            foreach (var t in Children(templates, "DAType"))
            {
                _daTypes[Attr(t, "id")] = Children(t, "BDA")
                    .Select(b => new BdaDef(Attr(b, "name"), Attr(b, "bType"), NullIfEmpty(Attr(b, "type")),
                        int.TryParse(Attr(b, "count"), out var c) ? c : 0))
                    .ToList();
            }

            foreach (var t in Children(templates, "EnumType"))
            {
                var map = new Dictionary<int, string>();
                foreach (var v in Children(t, "EnumVal"))
                {
                    if (int.TryParse(Attr(v, "ord"), out var ord))
                        map[ord] = v.Value.Trim();
                }
                _enumTypes[Attr(t, "id")] = map;
            }
        }

        /// <summary>
        /// LD 的 MMS domain 名稱：LDevice 有 ldName 時用 ldName，否則為 IED name + inst。
        /// 參照的 LD 不在 CID 中時退回 IED name + inst。
        /// </summary>
        public string LdDomain(string iedName, string ldInst) =>
            _ldDomainByKey.TryGetValue($"{iedName}|{ldInst}", out var domain) ? domain : iedName + ldInst;

        private static string LnName(string prefix, string lnClass, string inst) => $"{prefix}{lnClass}{inst}";

        private static List<int> Append(List<int> path, int idx) => new(path) { idx };

        private static XElement? Child(XElement e, string localName) =>
            e.Elements().FirstOrDefault(x => x.Name.LocalName == localName);

        private static IEnumerable<XElement> Children(XElement e, string localName) =>
            e.Elements().Where(x => x.Name.LocalName == localName);

        private static string Attr(XElement e, string name) => (string?)e.Attribute(name) ?? string.Empty;

        private static bool Bool(XElement e, string name)
        {
            string? v = (string?)e.Attribute(name);
            return string.Equals(v, "true", StringComparison.OrdinalIgnoreCase) || v == "1";
        }

        private static SclEdition DetectEdition(XElement root)
        {
            string version = Attr(root, "version");
            string revision = Attr(root, "revision");
            // ED1: 無 version 屬性 (預設 2003)；ED2: 2007 revision A；
            // ED2.1: 2007 revision B；ED2.2: 2007 revision C
            if (string.IsNullOrEmpty(version) || version == "2003")
                return SclEdition.Edition1;
            if (version == "2007")
            {
                return revision switch
                {
                    "B" => SclEdition.Edition21,
                    "C" => SclEdition.Edition22,
                    _ => SclEdition.Edition2
                };
            }
            return SclEdition.Unknown;
        }

        private void CollectControlPoints(string iedName, string ldInst, string lnName, XElement ln)
        {
            if (!_lnTypeByKey.TryGetValue($"{iedName}|{ldInst}|{lnName}", out var lnType)) return;
            if (!_lnTypeDos.TryGetValue(lnType, out var dos)) return;

            // DOI/DAI 中實例化的 ctlModel 優先於 DOType 預設值
            var ctlModelByDo = new Dictionary<string, int>();
            foreach (var doi in Children(ln, "DOI"))
            {
                var dai = Children(doi, "DAI").FirstOrDefault(d => Attr(d, "name") == "ctlModel");
                var val = dai == null ? null : Child(dai, "Val")?.Value.Trim();
                if (ParseCtlModel(val) is int ctlModel)
                    ctlModelByDo[Attr(doi, "name")] = ctlModel;
            }

            foreach (var (doName, doTypeId) in dos)
            {
                string cdc = _doTypeCdc.TryGetValue(doTypeId, out var c) ? c : string.Empty;
                bool hasOper = _doTypes.TryGetValue(doTypeId, out var children) &&
                               children.Any(ch => !ch.IsSdo && ch.Da?.Fc == "CO" &&
                                                  ch.Name is "Oper" or "SBOw" or "SBO");
                bool controllableCdc = cdc is "SPC" or "DPC" or "INC" or "APC" or "BSC" or "ISC";
                if (!controllableCdc && !hasOper) continue;

                int? ctlModel = ctlModelByDo.TryGetValue(doName, out var m)
                    ? m
                    : _doTypeCtlModel.TryGetValue(doTypeId, out var d) ? d : null;
                if (ctlModel == 0) continue; // status-only 不可下控
                // 無 Oper/SBO 結構且 ctlModel 未知（如 Mod）不是可下控點
                if (!hasOper && ctlModel is not > 0) continue;

                ControlPoints.Add(new ControlPointInfo(
                    iedName, ldInst, lnName, doName,
                    $"{LdDomain(iedName, ldInst)}/{lnName}.{doName}", cdc, ctlModel));
            }
        }

        private static string? NullIfEmpty(string s) => string.IsNullOrEmpty(s) ? null : s;

        /// <summary>
        /// ctlModel 的 Val 可能是數字（0-4）或 Enum 文字
        /// （如 sbo-with-enhanced-security，現場 CID 常見後者）。
        /// </summary>
        private static int? ParseCtlModel(string? val)
        {
            if (string.IsNullOrWhiteSpace(val)) return null;
            if (int.TryParse(val.Trim(), out var n)) return n;
            return val.Trim().ToLowerInvariant() switch
            {
                "status-only" => 0,
                "direct-with-normal-security" => 1,
                "sbo-with-normal-security" => 2,
                "direct-with-enhanced-security" => 3,
                "sbo-with-enhanced-security" => 4,
                _ => null
            };
        }
    }
}
