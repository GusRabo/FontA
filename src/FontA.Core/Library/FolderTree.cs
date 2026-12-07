namespace FontA.Core.Library;

/// <summary>One folder in the sidebar. Its files include those of every folder inside it.</summary>
public sealed class FolderNode
{
    public required string Key { get; init; }
    public required string Display { get; init; }
    /// <summary>0 for a folder you added (or one that belongs to none), 1 for a folder inside it, and so on.</summary>
    public required int Depth { get; init; }
    /// <summary>Every font file in this folder and below, with how many fonts each holds.</summary>
    public List<(string Path, int Count)> Files { get; } = new();
    public List<FolderNode> Children { get; } = new();
    /// <summary>True when some fonts sit directly in this folder, not only in folders inside it.</summary>
    public bool HasOwnFiles { get; internal set; }
}

/// <summary>
/// Arranges font files into the folders they really sit in: each folder you added, with its folders inside it, so that
/// for example "2022" holds everything below it and can be switched on as a whole or opened to pick from.
/// </summary>
public static class FolderTree
{
    public static IReadOnlyList<FolderNode> Build(IEnumerable<(string Path, int Count)> files, IReadOnlyList<string> roots)
    {
        // A folder added inside another added folder is just part of the outer one.
        var trimmed = roots.Select(r => r.TrimEnd('\\', '/')).Where(r => r.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var outer = trimmed.Where(r => !trimmed.Any(o => IsBelow(r, o))).ToList();

        var top = new List<FolderNode>();
        var byKey = new Dictionary<string, FolderNode>(StringComparer.OrdinalIgnoreCase);

        FolderNode Node(string key, int depth, List<FolderNode> siblings)
        {
            if (byKey.TryGetValue(key, out var n)) return n;
            n = new FolderNode { Key = key, Display = FolderGrouping.Display(key, outer), Depth = depth };
            byKey[key] = n;
            siblings.Add(n);
            return n;
        }

        foreach (var file in files)
        {
            var folder = FolderGrouping.FolderOf(file.Path);
            if (FolderGrouping.IsSystemFolder(folder))
            {
                var system = Node(FolderGrouping.SystemKey, 0, top);
                system.Files.Add(file);
                system.HasOwnFiles = true;
                continue;
            }

            var root = outer.FirstOrDefault(r => folder.Equals(r, StringComparison.OrdinalIgnoreCase) || IsBelow(folder, r)) ?? folder;
            var node = Node(root, 0, top);
            node.Files.Add(file);
            if (!folder.Equals(root, StringComparison.OrdinalIgnoreCase))
            {
                var key = root;
                foreach (var part in folder[(root.Length + 1)..].Split('\\', StringSplitOptions.RemoveEmptyEntries))
                {
                    key += "\\" + part;
                    node = Node(key, node.Depth + 1, node.Children);
                    node.Files.Add(file);
                }
            }
            node.HasOwnFiles = true;
        }

        Sort(top);
        return top;
    }

    private static bool IsBelow(string folder, string parent) =>
        folder.Length > parent.Length + 1 && folder.StartsWith(parent + "\\", StringComparison.OrdinalIgnoreCase);

    private static void Sort(List<FolderNode> nodes)
    {
        nodes.Sort((a, b) =>
        {
            int system = (a.Key == FolderGrouping.SystemKey ? 0 : 1) - (b.Key == FolderGrouping.SystemKey ? 0 : 1);
            if (system != 0) return system;
            int byName = FolderGrouping.NaturalCompare(a.Display, b.Display);
            return byName != 0 ? byName : string.Compare(a.Key, b.Key, StringComparison.OrdinalIgnoreCase);
        });
        foreach (var n in nodes) Sort(n.Children);
    }
}
