using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Ampm2.Sys;

/// <summary>
/// The Saved list's categories: which category each app (by pm2 name) belongs to, and which category groups are
/// collapsed. Stored in categories.json next to the Saved list, not inside it, so exports stay plain ecosystem files
/// that pm2 can start as they are. An app without a category is shown under <see cref="NoCategory"/>.
/// </summary>
public sealed class SavedCategories
{
    public static string FilePath => Path.Combine(DataPaths.Dir, "categories.json");

    /// <summary>The heading of the group that holds the apps without a category.</summary>
    public const string NoCategory = "No category";

    private readonly string _path;
    private readonly Dictionary<string, string> _byApp = new(StringComparer.OrdinalIgnoreCase);
    // collapsed groups by category name; "" = the No category group
    private readonly HashSet<string> _collapsed = new(StringComparer.OrdinalIgnoreCase);
    // the same for the Processes page, which can show the same categories; kept apart so each page folds on its own
    private readonly HashSet<string> _collapsedProcesses = new(StringComparer.OrdinalIgnoreCase);
    // the colour each category got when it first appeared (a Palette entry), so two categories differ while colours are free
    private readonly Dictionary<string, string> _colors = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>The store the app loaded (<see cref="Load()"/>); <see cref="ColorFor"/> reads its colours.</summary>
    public static SavedCategories? Current { get; private set; }

    private SavedCategories(string path) { _path = path; }

    /// <summary>The app's category, or "" when it has none.</summary>
    public string Get(string app) => _byApp.TryGetValue(app, out var c) ? c : "";

    /// <summary>Every category in use, A–Z.</summary>
    public IReadOnlyList<string> All => _byApp.Values.Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(c => c, StringComparer.OrdinalIgnoreCase).ToList();

    public bool Any => _byApp.Count > 0;

    /// <summary>A category name as stored: trimmed, inner whitespace collapsed, at most 60 characters; "" for none.</summary>
    public static string Clean(string? category)
    {
        var c = string.Join(' ', (category ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (c.Equals(NoCategory, StringComparison.OrdinalIgnoreCase)) return "";
        return c.Length > 60 ? c[..60].TrimEnd() : c;
    }

    /// <summary>
    /// Puts the apps in a category ("" removes it). An existing category is matched case-insensitively and keeps
    /// its spelling, so "backend" joins "Backend". Saves, and returns true when something changed.
    /// </summary>
    public bool Set(IEnumerable<string> apps, string? category)
    {
        var c = Clean(category);
        if (c.Length > 0) c = All.FirstOrDefault(x => x.Equals(c, StringComparison.OrdinalIgnoreCase)) ?? c;
        bool changed = false;
        foreach (var a in apps.Where(a => !string.IsNullOrEmpty(a)))
        {
            if (c.Length == 0) changed |= _byApp.Remove(a);
            else if (Get(a) != c) { _byApp[a] = c; changed = true; }
        }
        if (changed) { DropUnusedCollapsed(); AssignColors(); Save(); }
        return changed;
    }

    /// <summary>Follows a renamed app (its saved definition got a new name).</summary>
    public void Rename(string oldApp, string newApp)
    {
        if (oldApp.Equals(newApp, StringComparison.Ordinal) || !_byApp.Remove(oldApp, out var c)) return;
        _byApp[newApp] = c;
        Save();
    }

    /// <summary>Forgets apps removed from the Saved list.</summary>
    public void Forget(IEnumerable<string> apps)
    {
        bool changed = false;
        foreach (var a in apps) changed |= _byApp.Remove(a);
        if (changed) { DropUnusedCollapsed(); AssignColors(); Save(); }
    }

    /// <summary>Renames a category for every app in it (merging into an existing one of the new name).</summary>
    public bool RenameCategory(string from, string? to)
    {
        var apps = _byApp.Where(kv => kv.Value.Equals(from, StringComparison.OrdinalIgnoreCase)).Select(kv => kv.Key).ToList();
        if (apps.Count == 0) return false;
        bool wasCollapsed = _collapsed.Contains(from);
        bool wasCollapsedProcesses = _collapsedProcesses.Contains(from);
        var target = Clean(to);
        bool merges = All.Any(x => !x.Equals(from, StringComparison.OrdinalIgnoreCase) && x.Equals(target, StringComparison.OrdinalIgnoreCase));
        if (target.Length > 0 && !merges && _colors.Remove(from, out var color)) _colors[target] = color;
        foreach (var a in apps) _byApp.Remove(a);
        Set(apps, to);
        var stored = target.Length == 0 ? "" : All.FirstOrDefault(x => x.Equals(target, StringComparison.OrdinalIgnoreCase)) ?? target;
        if (wasCollapsed) _collapsed.Add(stored);
        if (wasCollapsedProcesses) _collapsedProcesses.Add(stored);
        DropUnusedCollapsed();
        Save();
        return true;
    }

    /// <summary>Whether a category group is folded: in the Saved list, or with <paramref name="processes"/> on the Processes page.</summary>
    public bool IsCollapsed(string category, bool processes = false) => (processes ? _collapsedProcesses : _collapsed).Contains(Clean(category));

    public void SetCollapsed(string category, bool collapsed, bool processes = false)
    {
        var c = Clean(category);
        var set = processes ? _collapsedProcesses : _collapsed;
        if (collapsed ? set.Add(c) : set.Remove(c)) Save();
    }

    private void DropUnusedCollapsed()
    {
        var used = new HashSet<string>(_byApp.Values, StringComparer.OrdinalIgnoreCase) { "" };
        _collapsed.RemoveWhere(c => !used.Contains(c));
        _collapsedProcesses.RemoveWhere(c => !used.Contains(c));
    }

    public static SavedCategories Load() => Current = Load(FilePath);

    public static SavedCategories Load(string path)
    {
        var s = new SavedCategories(path);
        try
        {
            if (!File.Exists(path)) return s;
            var root = JsonNode.Parse(File.ReadAllText(path));
            if (root?["apps"] is JsonObject o)
                foreach (var (app, v) in o)
                    if (v is JsonValue jv && jv.TryGetValue<string>(out var c) && Clean(c) is { Length: > 0 } cc) s._byApp[app] = cc;
            if (root?["collapsed"] is JsonArray arr)
                foreach (var v in arr)
                    if (v is JsonValue jv && jv.TryGetValue<string>(out var c)) s._collapsed.Add(Clean(c));
            if (root?["collapsedProcesses"] is JsonArray parr)
                foreach (var v in parr)
                    if (v is JsonValue jv && jv.TryGetValue<string>(out var c)) s._collapsedProcesses.Add(Clean(c));
            if (root?["colors"] is JsonObject co)
                foreach (var (cat, v) in co)
                    if (v is JsonValue jv && jv.TryGetValue<string>(out var hex) && Array.IndexOf(Palette, hex) >= 0) s._colors[Clean(cat)] = hex;
        }
        catch { }   // a damaged file only loses the grouping
        if (s.AssignColors()) s.Save();   // a file from before colours, or edited by hand
        return s;
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var apps = new JsonObject();
            foreach (var (a, c) in _byApp.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) apps[a] = c;
            var root = new JsonObject
            {
                ["apps"] = apps,
                ["collapsed"] = new JsonArray(_collapsed.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).Select(c => (JsonNode)JsonValue.Create(c)!).ToArray()),
            };
            var colors = new JsonObject();
            foreach (var (c, hex) in _colors.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) colors[c] = hex;
            root["colors"] = colors;
            root["collapsedProcesses"] = new JsonArray(_collapsedProcesses.OrderBy(c => c, StringComparer.OrdinalIgnoreCase).Select(c => (JsonNode)JsonValue.Create(c)!).ToArray());
            var tmp = _path + ".tmp";
            File.WriteAllText(tmp, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true }), new UTF8Encoding(false));
            File.Move(tmp, _path, true);
        }
        catch { }
    }

    /// <summary>
    /// The heading colour of a category, from a palette that reads on dark and light backgrounds; red and plain green
    /// are left out (they mean errored / online in ampm2). A category keeps the colour it got when it first appeared
    /// (stored in categories.json, the same in both apps); a name the loaded store does not know gets its hash colour.
    /// No category gets null: the host uses its neutral text colour.
    /// </summary>
    public static string? ColorFor(string category)
    {
        var c = Clean(category);
        if (c.Length == 0) return null;
        return Current != null && Current._colors.TryGetValue(c, out var hex) ? hex : Palette[HashIndex(c)];
    }

    /// <summary>This store's colour of a category (see <see cref="ColorFor"/>).</summary>
    public string? ColorOf(string category)
    {
        var c = Clean(category);
        if (c.Length == 0) return null;
        return _colors.TryGetValue(c, out var hex) ? hex : Palette[HashIndex(c)];
    }

    private static int HashIndex(string category)
    {
        uint h = 2166136261;                                   // FNV-1a over the lower-cased name: stable across runs
        foreach (var ch in category.ToLowerInvariant()) { h ^= ch; h *= 16777619; }
        return (int)(h % (uint)Palette.Length);
    }

    /// <summary>
    /// Gives every category in use without a colour the first free palette colour, starting at its hash colour, and
    /// forgets the colours of categories no longer in use. Returns true when something changed.
    /// </summary>
    private bool AssignColors()
    {
        var used = All;
        bool changed = _colors.Keys.Where(k => !used.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList()
            .Aggregate(false, (ch, k) => _colors.Remove(k) | ch);
        foreach (var c in used)
        {
            if (_colors.ContainsKey(c)) continue;
            var taken = new HashSet<string>(_colors.Values, StringComparer.OrdinalIgnoreCase);
            int start = HashIndex(c);
            var pick = Palette[start];
            for (int i = 0; i < Palette.Length; i++)
                if (!taken.Contains(Palette[(start + i) % Palette.Length])) { pick = Palette[(start + i) % Palette.Length]; break; }
            _colors[c] = pick;
            changed = true;
        }
        return changed;
    }

    public static readonly string[] Palette =
    {
        "#6366F1", // indigo
        "#0EA5E9", // sky
        "#8B5CF6", // violet
        "#F59E0B", // amber
        "#EC4899", // pink
        "#14B8A6", // teal
        "#F97316", // orange
        "#3B82F6", // blue
        "#D946EF", // fuchsia
        "#06B6D4", // cyan
    };

    /// <summary>Sort key for a group: named categories A–Z, then No category last.</summary>
    public static int CompareGroups(string a, string b)
    {
        if (a.Length == 0 || b.Length == 0) return (a.Length == 0).CompareTo(b.Length == 0);
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);
    }
}
