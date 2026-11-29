using System.Text.Json;

namespace Poise;

// How Poise's two data files are versioned, checked and brought up to date when they are loaded.
//
// Identifier scheme 1 is what 0.1.2, 0.2.0 and 0.2.1 wrote: five switches carried names from another platform.
// Scheme 2 (0.3.0) uses Windows names. The rename is idempotent and runs on every load, because an older
// version that opens these files writes them back with the old names and without the marker.
//
// preferences.json records the scheme as "Version". No earlier version checks that number, so they still read it.
// journal.json keeps "Version": 1, which is its structure and has not changed (0.2.1 refuses any other value,
// and would then not start), and records the scheme separately as "Identifiers". An older version ignores that
// member, keeps any entry whose name it does not know, and says so; nothing is lost in either direction.
public static class Schema
{
    public const int Current = 2;
    public static readonly IReadOnlyDictionary<string, string> Renamed = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["dock"] = "taskbar", ["menuBar"] = "trayIcons", ["nightShift"] = "nightLight", ["trueTone"] = "adaptiveColor", ["airPods"] = "headphones",
    };
    public static string Id(string id) => Renamed.GetValueOrDefault(id, id);

    static int? Peek(string text, string member)
    {
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
            foreach (var p in doc.RootElement.EnumerateObject())
                if (p.Name.Equals(member, StringComparison.OrdinalIgnoreCase) && p.Value.ValueKind == JsonValueKind.Number && p.Value.TryGetInt32(out int n)) return n;
        }
        catch (JsonException) { }
        return null;
    }
    // The file exactly as it was before this version rewrote it. Never overwrites an earlier copy.
    static string Backup(FileStore store, string name, int version)
    {
        string source = store.PathOf(name), stem = $"{source}.v{version}-{DateTime.UtcNow:yyyyMMddHHmmss}", copy = stem;
        for (int i = 2; File.Exists(copy); i++) copy = $"{stem}-{i}";
        File.Copy(source, copy);
        return Path.GetFileName(copy);
    }

    // Settings are not safety-critical: an unreadable file falls back to its backup and then to defaults
    // (FileStore.LoadOrRecover), and anything out of range is put back in range rather than refused.
    public static Preferences LoadPreferences(FileStore store, out string? notice)
    {
        const string name = "preferences.json";
        var preferences = store.LoadOrRecover(name, () => new Preferences(), out notice);
        if (!File.Exists(store.PathOf(name))) return preferences.Normalize();
        // A file with no version member predates the check, so it is the first scheme.
        int found = Peek(File.ReadAllText(store.PathOf(name)), nameof(Preferences.Version)) ?? 1;
        bool renamed = preferences.RenameIdentifiers();
        preferences.Normalize();
        if (found == Current && !renamed) return preferences;
        string kept = Backup(store, name, found);
        if (found > Current)
        {
            string newer = $"Your settings were last saved by a newer version of Poise. Settings this version does not know may be lost; a copy was kept as {kept}.";
            notice = notice == null ? newer : notice + " " + newer;
        }
        preferences.Version = Current;
        store.Save(name, preferences);
        Log.Write($"settings brought up to date from version {found}; the previous file was kept as {kept}");
        return preferences;
    }

    // The journal is what lets Poise undo its changes, so it is never replaced or guessed at: a file that is not
    // JSON, or has a structure this version does not know, stops startup with the file untouched. A readable
    // journal is repaired in memory (see Journal.Validate) so that one damaged record cannot stop the rest.
    public static Journal LoadJournal(FileStore store)
    {
        const string name = "journal.json";
        if (!File.Exists(store.PathOf(name))) return new Journal();
        string text = File.ReadAllText(store.PathOf(name));
        var journal = JsonSerializer.Deserialize<Journal>(text, FileStore.Json) ?? throw new InvalidDataException($"{name} is empty.");
        if (journal.Version != 1) throw new InvalidDataException("Unknown restoration journal version. Existing data was preserved.");
        int found = Peek(text, nameof(Journal.Identifiers)) ?? 1;
        journal.Validate();
        bool renamed = false;
        foreach (var entry in journal.Entries) { string id = Id(entry.Switch); if (id != entry.Switch) { entry.Switch = id; renamed = true; } }
        // A newer scheme is left as it is: records this version cannot name are kept and reported, never dropped.
        journal.Identifiers = Math.Max(found, Current);
        if (found >= Current && !renamed) return journal;
        string kept = Backup(store, name, found);
        store.Save(name, journal);
        Log.Write($"restoration journal brought up to date from identifier scheme {found}; the previous file was kept as {kept}");
        return journal;
    }
}
