using System.Text.Json;

namespace Poise;

public static class DataMigration
{
    // Import a stopped previous installation's data as one directory snapshot. Never merge or overwrite.
    public static Result<bool> ImportIfMissing(string previousRoot, string targetRoot)
    {
        string previous = Path.GetFullPath(previousRoot), target = Path.GetFullPath(targetRoot);
        if (Directory.Exists(target) || !Directory.Exists(previous)) return Result<bool>.Success(false);
        string stage = target + ".import-" + Guid.NewGuid().ToString("N");
        try
        {
            string journalPath = Path.Combine(previous, "journal.json");
            if (File.Exists(journalPath))
            {
                Journal? journal;
                try { journal = JsonSerializer.Deserialize<Journal>(File.ReadAllText(journalPath), FileStore.Json); }
                catch (JsonException) { return Result<bool>.Fail(FailureKind.Invalid, "The previous restoration journal could not be read. Its data was preserved. Repair it in the previous installation before importing settings."); }
                if (journal is null || journal.Version != 1 || journal.Entries is null) return Result<bool>.Fail(FailureKind.Invalid, "The previous restoration journal format is not recognized. Its data was preserved.");
                if (journal.Recording || journal.Entries.Count > 0) return Result<bool>.Fail(FailureKind.Conflict, "The previous installation has changes awaiting restoration. Open it, choose Restore Everything, then quit before starting Poise.");
            }
            Directory.CreateDirectory(stage);
            foreach (string name in new[] { "preferences.json", "journal.json", "startup-backup.json" })
            foreach (string suffix in new[] { "", ".bak" })
            {
                string source = Path.Combine(previous, name + suffix);
                if (!File.Exists(source)) continue;
                using var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read);
                using var output = new FileStream(Path.Combine(stage, name + suffix), FileMode.CreateNew, FileAccess.Write, FileShare.None);
                input.CopyTo(output); output.Flush(true);
            }
            Directory.Move(stage, target);
            return Result<bool>.Success(true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Result<bool>.Fail(FailureKind.Io, $"Settings could not be imported. Previous data is unchanged; the import snapshot is at {stage}. {ex.Message}");
        }
    }
}
