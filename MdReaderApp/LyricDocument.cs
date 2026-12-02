using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace MdReaderApp;

public class LyricDocument
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Title { get; set; } = "";
    public string OriginalLyric { get; set; } = "";
    public string TranslateLyric { get; set; } = "";
    public string VietnameseLyric { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime UpdatedAt { get; set; } = DateTime.Now;

    [JsonIgnore]
    public string UpdatedAtDisplay => UpdatedAt.ToString("dd/MM/yyyy HH:mm");

    [JsonIgnore]
    public string PreviewText
    {
        get
        {
            string? firstLine = GetFirstNonEmptyLine(OriginalLyric)
                             ?? GetFirstNonEmptyLine(TranslateLyric)
                             ?? GetFirstNonEmptyLine(VietnameseLyric);

            if (string.IsNullOrWhiteSpace(firstLine))
                return "(Chưa có nội dung)";

            return firstLine.Length > 55 ? firstLine[..55] + "…" : firstLine;
        }
    }

    private static string? GetFirstNonEmptyLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        using var reader = new StringReader(text);
        string? line;
        while ((line = reader.ReadLine()) != null)
        {
            string trimmed = line.Trim();
            if (!string.IsNullOrEmpty(trimmed))
                return trimmed;
        }
        return null;
    }
}

public static class LyricStorageManager
{
    private static readonly string LegacyAppDataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MdReaderApp",
        "Lyrics"
    );

    private static readonly string LyricsFolder = ResolveLyricsFolder();
    private static bool _migrationChecked = false;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static string StorageFolderPath => LyricsFolder;

    private static string ResolveLyricsFolder()
    {
        // Search upward from executable directory and working directory to find the code workspace root
        // (avoids saving inside bin/, obj/, dist/, or AppData)
        string?[] startPoints = { AppContext.BaseDirectory, Environment.CurrentDirectory };

        foreach (string? start in startPoints)
        {
            if (string.IsNullOrWhiteSpace(start)) continue;

            var dir = new DirectoryInfo(start);
            for (int depth = 0; depth < 8 && dir != null; depth++, dir = dir.Parent)
            {
                // Case 1: Workspace root containing MdReaderApp\MdReaderApp.csproj
                if (File.Exists(Path.Combine(dir.FullName, "MdReaderApp", "MdReaderApp.csproj")))
                {
                    return Path.Combine(dir.FullName, "Lyrics");
                }

                // Case 2: Inside MdReaderApp project folder itself
                if (File.Exists(Path.Combine(dir.FullName, "MdReaderApp.csproj")))
                {
                    if (dir.Parent != null &&
                        (File.Exists(Path.Combine(dir.Parent.FullName, "build.bat")) ||
                         File.Exists(Path.Combine(dir.Parent.FullName, "README.md"))))
                    {
                        return Path.Combine(dir.Parent.FullName, "Lyrics");
                    }
                    return Path.Combine(dir.FullName, "Lyrics");
                }
            }
        }

        // Fallback for standalone portable deployment outside the source repository:
        // keep Lyrics folder right beside the executable (never hidden in AppData)
        return Path.Combine(AppContext.BaseDirectory, "Lyrics");
    }

    public static void EnsureInitializedAndMigrated()
    {
        Directory.CreateDirectory(LyricsFolder);

        if (_migrationChecked) return;
        _migrationChecked = true;

        try
        {
            if (!Directory.Exists(LegacyAppDataFolder)) return;
            if (string.Equals(Path.GetFullPath(LegacyAppDataFolder), Path.GetFullPath(LyricsFolder), StringComparison.OrdinalIgnoreCase))
                return;

            foreach (string legacyFile in Directory.GetFiles(LegacyAppDataFolder, "*.json"))
            {
                try
                {
                    string json = File.ReadAllText(legacyFile, Encoding.UTF8);
                    var doc = JsonSerializer.Deserialize<LyricDocument>(json);
                    if (doc == null || string.IsNullOrWhiteSpace(doc.Id)) continue;

                    if (FindExistingFileById(doc.Id) == null)
                    {
                        SaveInternal(doc, updateTimestamp: false);
                    }

                    // Move completed safely: remove old copy from AppData so deleted items won't reappear
                    File.Delete(legacyFile);
                }
                catch
                {
                    // Skip problematic file and continue migrating others
                }
            }
        }
        catch
        {
            // Ignore migration errors
        }
    }

    public static List<LyricDocument> LoadAll()
    {
        EnsureInitializedAndMigrated();

        var list = new List<LyricDocument>();
        try
        {
            if (!Directory.Exists(LyricsFolder))
                return list;

            foreach (string file in Directory.GetFiles(LyricsFolder, "*.json"))
            {
                try
                {
                    string json = File.ReadAllText(file, Encoding.UTF8);
                    var doc = JsonSerializer.Deserialize<LyricDocument>(json);
                    if (doc != null && !string.IsNullOrWhiteSpace(doc.Id))
                    {
                        list.Add(doc);
                    }
                }
                catch
                {
                    // Skip malformed file
                }
            }
        }
        catch
        {
            // Ignore directory read errors
        }

        return list.OrderByDescending(d => d.UpdatedAt).ToList();
    }

    public static LyricDocument? LoadById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        EnsureInitializedAndMigrated();

        string? path = FindExistingFileById(id);
        if (path == null || !File.Exists(path)) return null;

        try
        {
            string json = File.ReadAllText(path, Encoding.UTF8);
            return JsonSerializer.Deserialize<LyricDocument>(json);
        }
        catch
        {
            return null;
        }
    }

    public static void Save(LyricDocument doc)
    {
        EnsureInitializedAndMigrated();
        SaveInternal(doc, updateTimestamp: true);
    }

    private static void SaveInternal(LyricDocument doc, bool updateTimestamp)
    {
        if (string.IsNullOrWhiteSpace(doc.Id))
        {
            doc.Id = Guid.NewGuid().ToString("N");
        }

        Directory.CreateDirectory(LyricsFolder);
        if (updateTimestamp)
        {
            doc.UpdatedAt = DateTime.Now;
        }

        string? oldPath = FindExistingFileById(doc.Id);
        string targetPath = BuildFilePath(doc);

        string json = JsonSerializer.Serialize(doc, JsonOptions);
        File.WriteAllText(targetPath, json, Encoding.UTF8);

        // If title changed and filename changed, remove old file cleanly
        if (oldPath != null &&
            !string.Equals(Path.GetFullPath(oldPath), Path.GetFullPath(targetPath), StringComparison.OrdinalIgnoreCase) &&
            File.Exists(oldPath))
        {
            try
            {
                File.Delete(oldPath);
            }
            catch { }
        }
    }

    public static void Delete(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return;
        EnsureInitializedAndMigrated();

        try
        {
            string? path = FindExistingFileById(id);
            if (path != null && File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Ignore deletion errors
        }
    }

    private static string? FindExistingFileById(string id)
    {
        if (!Directory.Exists(LyricsFolder)) return null;

        string safeId = SanitizeId(id);

        // Fast check for direct id filename
        string directPath = Path.Combine(LyricsFolder, $"{safeId}.json");
        if (File.Exists(directPath)) return directPath;

        // Scan json files in Lyrics folder for matching Id
        foreach (string file in Directory.GetFiles(LyricsFolder, "*.json"))
        {
            try
            {
                string json = File.ReadAllText(file, Encoding.UTF8);
                var doc = JsonSerializer.Deserialize<LyricDocument>(json);
                if (doc != null && string.Equals(doc.Id, id, StringComparison.OrdinalIgnoreCase))
                {
                    return file;
                }
            }
            catch
            {
                // Skip unreadable file
            }
        }

        return null;
    }

    private static string BuildFilePath(LyricDocument doc)
    {
        string safeId = SanitizeId(doc.Id);
        string shortId = safeId.Length > 8 ? safeId[..8] : safeId;
        string safeTitle = SanitizeFileName(doc.Title);

        string fileName = string.IsNullOrEmpty(safeTitle)
            ? $"{safeId}.json"
            : $"{safeTitle}_{shortId}.json";

        return Path.Combine(LyricsFolder, fileName);
    }

    private static string SanitizeId(string id)
    {
        string safe = string.Concat(id.Where(c => char.IsLetterOrDigit(c) || c == '-' || c == '_'));
        return string.IsNullOrEmpty(safe) ? Guid.NewGuid().ToString("N") : safe;
    }

    private static string SanitizeFileName(string? title)
    {
        if (string.IsNullOrWhiteSpace(title)) return "";

        char[] invalidChars = Path.GetInvalidFileNameChars();
        var sb = new StringBuilder(title.Length);
        foreach (char c in title.Trim())
        {
            sb.Append(invalidChars.Contains(c) ? '_' : c);
        }

        string cleaned = sb.ToString().Trim().TrimEnd('.');
        while (cleaned.Contains("  "))
        {
            cleaned = cleaned.Replace("  ", " ");
        }

        if (cleaned.Length > 60)
        {
            cleaned = cleaned[..60].Trim().TrimEnd('.');
        }

        return cleaned;
    }
}
