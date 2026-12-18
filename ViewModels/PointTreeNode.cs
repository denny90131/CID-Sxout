using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;

namespace CidSxout.ViewModels
{
    /// <summary>
    /// 點位樹狀導覽的節點：全部 → LD → LN → DO。
    /// 選取節點即以 Reference 前綴篩選點位；樹只負責「找」，數值仍在右側卡片 / 清單顯示。
    /// </summary>
    public partial class PointTreeNode : ObservableObject
    {
        public string Name { get; }

        /// <summary>節點類型標籤，例如 LD、LN、DO；根節點為空字串。</summary>
        public string Kind { get; }

        /// <summary>Reference 前綴；null 代表根節點 (不限制)。</summary>
        public string? Prefix { get; }

        public int Count { get; }

        public ObservableCollection<PointTreeNode> Children { get; } = new();

        [ObservableProperty] private bool _isExpanded;

        public PointTreeNode(string name, string kind, string? prefix, int count)
        {
            Name = name;
            Kind = kind;
            Prefix = prefix;
            Count = count;
        }

        public bool Matches(string tagName) =>
            Prefix == null || tagName.StartsWith(Prefix, StringComparison.Ordinal);

        /// <summary>
        /// 依點位建立樹。LN.DO 取自 ChannelViewModel.Title (已去掉 DA 路徑)，
        /// DO 含 SDO 時 (例如 PhV.phsA) 整段當作 DO 名稱。
        /// </summary>
        public static PointTreeNode Build(IReadOnlyCollection<ChannelViewModel> channels)
        {
            var root = new PointTreeNode("全部點位", string.Empty, null, channels.Count) { IsExpanded = true };

            foreach (var ld in channels.Where(c => c.LdName.Length > 0)
                         .GroupBy(c => c.LdName, StringComparer.Ordinal)
                         .OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                var ldNode = new PointTreeNode(ld.Key, "LD", ld.Key + "/", ld.Count());

                foreach (var ln in ld.GroupBy(c => SplitTitle(c.Title).Ln, StringComparer.Ordinal)
                             .OrderBy(g => g.Key, StringComparer.Ordinal))
                {
                    var lnNode = new PointTreeNode(ln.Key, "LN", $"{ld.Key}/{ln.Key}.", ln.Count());

                    foreach (var dobj in ln.GroupBy(c => SplitTitle(c.Title).Do, StringComparer.Ordinal)
                                 .Where(g => g.Key.Length > 0)
                                 .OrderBy(g => g.Key, StringComparer.Ordinal))
                    {
                        lnNode.Children.Add(new PointTreeNode(dobj.Key, "DO", $"{ld.Key}/{ln.Key}.{dobj.Key}.", dobj.Count()));
                    }

                    ldNode.Children.Add(lnNode);
                }

                root.Children.Add(ldNode);
            }

            // 只有一個 LD 時預設展開，少點一次
            if (root.Children.Count == 1) root.Children[0].IsExpanded = true;
            return root;
        }

        private static (string Ln, string Do) SplitTitle(string title)
        {
            int dot = title.IndexOf('.');
            return dot < 0 ? (title, string.Empty) : (title[..dot], title[(dot + 1)..]);
        }
    }
}
