using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;

namespace ACEhole
{
    public partial class PlayerDetailsView
    {
        private TabPage  _allegiancePage;
        private TreeView _tree;
        private Label    _allegianceNote;
        private uint     _treeSubject;

        public event EventHandler AllegianceWanted;

        public bool AllegianceVisible => _tabs.SelectedTab == _allegiancePage;

        private TabPage BuildAllegianceTab()
        {
            _tree = new TreeView { Dock = DockStyle.Fill, HideSelection = false, BorderStyle = BorderStyle.None, ShowNodeToolTips = true };
            _tree.NodeMouseDoubleClick += (s, e) =>
            {
                if (e.Node.Tag is AllegianceMember member) CharacterChosen?.Invoke(member.Name);
            };

            _allegianceNote = UiKit.Note("");
            _allegianceNote.UseMnemonic = false;

            var refresh = UiKit.Button("Refresh", (s, e) => AllegianceWanted?.Invoke(this, EventArgs.Empty));

            _allegiancePage = new TabPage { Text = "Allegiance" };
            _allegiancePage.Controls.Add(_tree);
            _allegiancePage.Controls.Add(UiKit.Bar(refresh, _allegianceNote));

            return _allegiancePage;
        }

        public void ClearAllegiance(string message)
        {
            if (_tree == null) return;

            _treeSubject = 0;
            _tree.Nodes.Clear();
            _allegianceNote.Text = message;
        }

        public void ShowAllegiance(AllegianceTree allegiance)
        {
            var members = allegiance.Members.ToDictionary(m => m.Id);

            if (!members.TryGetValue(allegiance.Monarch, out var monarch))
            {
                ClearAllegiance("This character is not in an allegiance.");
                return;
            }

            var keep = _treeSubject == allegiance.Selected ? ExpandedIds() : null;
            var vassals = allegiance.Members.Where(m => m.Id != monarch.Id).ToLookup(m => m.Patron);
            var followers = CountFollowers(monarch.Id, vassals);

            var nodes = new Dictionary<uint, TreeNode>();
            var root = Node(monarch, followers, allegiance.Selected);
            nodes[monarch.Id] = root;

            var waiting = new Queue<uint>();
            waiting.Enqueue(monarch.Id);

            while (waiting.Count > 0)
            {
                var patron = waiting.Dequeue();

                foreach (var vassal in vassals[patron].OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase))
                {
                    if (nodes.ContainsKey(vassal.Id)) continue;

                    var node = Node(vassal, followers, allegiance.Selected);
                    nodes[vassal.Id] = node;
                    nodes[patron].Nodes.Add(node);
                    waiting.Enqueue(vassal.Id);
                }
            }

            _tree.BeginUpdate();
            try
            {
                _tree.Nodes.Clear();
                _tree.Nodes.Add(root);

                if (keep != null)
                {
                    foreach (var id in keep)
                        if (nodes.TryGetValue(id, out var node)) node.Expand();
                }

                if (nodes.TryGetValue(allegiance.Selected, out var selected))
                {
                    if (keep == null)
                    {
                        for (var parent = selected.Parent; parent != null; parent = parent.Parent) parent.Expand();
                        selected.ExpandAll();
                    }

                    _tree.SelectedNode = selected;
                    selected.EnsureVisible();
                }
            }
            finally
            {
                _tree.EndUpdate();
            }

            _treeSubject = allegiance.Selected;

            var name = string.IsNullOrEmpty(allegiance.Name) ? "" : allegiance.Name + ": ";
            var online = allegiance.Members.Count(m => m.Online);
            _allegianceNote.Text = $"{name}{allegiance.Members.Count:N0} members, {online:N0} online";
        }

        private static TreeNode Node(AllegianceMember member, Dictionary<uint, int> followers, uint selected)
        {
            followers.TryGetValue(member.Id, out var under);

            var text = $"{(member.Id == selected ? "► " : "")}{member.Name}  (level {member.Level}, rank {member.Rank})"
                     + (under > 0 ? $"  [{under:N0} under]" : "")
                     + (member.Online ? "  ● online" : "");

            return new TreeNode(text)
            {
                Tag         = member,
                ToolTipText = "Double-click to show this character"
            };
        }

        private static Dictionary<uint, int> CountFollowers(uint monarch, ILookup<uint, AllegianceMember> vassals)
        {
            var order = new List<(uint Id, uint Patron)>();
            var seen = new HashSet<uint> { monarch };
            var waiting = new Queue<uint>();
            waiting.Enqueue(monarch);

            while (waiting.Count > 0)
            {
                var patron = waiting.Dequeue();

                foreach (var vassal in vassals[patron])
                {
                    if (!seen.Add(vassal.Id)) continue;

                    order.Add((vassal.Id, patron));
                    waiting.Enqueue(vassal.Id);
                }
            }

            var counts = seen.ToDictionary(id => id, id => 0);

            for (int i = order.Count - 1; i >= 0; i--)
                counts[order[i].Patron] += counts[order[i].Id] + 1;

            return counts;
        }

        private List<uint> ExpandedIds()
        {
            var ids = new List<uint>();
            var waiting = new Stack<TreeNode>(_tree.Nodes.Cast<TreeNode>());

            while (waiting.Count > 0)
            {
                var node = waiting.Pop();

                if (node.IsExpanded && node.Tag is AllegianceMember member) ids.Add(member.Id);

                foreach (TreeNode child in node.Nodes) waiting.Push(child);
            }

            return ids;
        }
    }
}
