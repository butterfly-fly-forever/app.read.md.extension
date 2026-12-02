using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace MdReaderApp;

public class AppSettings
{
    public string? LastOpenedFolder { get; set; }
    public string? LastOpenedFile { get; set; }
    public List<string> RecentFolders { get; set; } = new();
    public bool IsDarkMode { get; set; } = false;
}

public static class SettingsManager
{
    private static readonly string SettingsFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "MdReaderApp"
    );

    private static readonly string SettingsFilePath = Path.Combine(SettingsFolder, "settings.json");

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true
    };

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                string json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize<AppSettings>(json);
                if (settings != null)
                {
                    // Clean up non-existing folders from recent list
                    settings.RecentFolders = settings.RecentFolders
                        .Where(Directory.Exists)
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();
                    return settings;
                }
            }
        }
        catch
        {
            // Ignore error and return new default
        }

        return new AppSettings();
    }

    public static void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(SettingsFolder);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsFilePath, json);
        }
        catch
        {
            // Ignore write errors
        }
    }

    public static void AddRecentFolder(AppSettings settings, string folderPath)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        string normalized = Path.GetFullPath(folderPath);

        // Remove existing if any
        settings.RecentFolders.RemoveAll(f => string.Equals(f, normalized, StringComparison.OrdinalIgnoreCase));

        // Insert at beginning
        settings.RecentFolders.Insert(0, normalized);

        // Keep maximum 15 recent folders
        if (settings.RecentFolders.Count > 15)
        {
            settings.RecentFolders = settings.RecentFolders.Take(15).ToList();
        }

        settings.LastOpenedFolder = normalized;
        Save(settings);
    }
}
