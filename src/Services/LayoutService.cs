using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace TahoeControlCenter.Services;

public enum ModuleSpanKind
{
    Pill2x1,
    Square2x2,
    Circle1x1,
    Slider4x1
}

public sealed class ControlLayoutConfig
{
    public string PreferredNetworkAdapter { get; set; } = string.Empty;
    public string ThemeOverride { get; set; } = "Auto"; // Auto, Light, Dark
    public List<string> TopLeftPills { get; set; } = new() { "network", "bluetooth" };
    public bool SwapTopColumns { get; set; } = false; // false: [2 pills | media 2x2], true: [media 2x2 | 2 pills]
    public List<string> RowOrder { get; set; } = new() { "top_block", "row_focus_circles", "row_monitor_audio", "slider_display", "slider_sound" };
    public List<string> MiddleRow2x1Pills { get; set; } = new() { "focus", "monitor", "audio" };
    public List<string> CircleButtons { get; set; } = new() { "projection", "darkmode" };
    public bool FocusRowCirclesOnLeft { get; set; } = false;
    public double BlurAmount { get; set; } = 0.0;
    public int SaturationPercent { get; set; } = 200;
    public int LightOpacityPercent { get; set; } = 0;
    public int DarkOpacityPercent { get; set; } = 20;
}

public sealed class LayoutService
{
    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true
    };

    public string ConfigDirectory { get; }
    public string ConfigPath { get; }
    public ControlLayoutConfig Config { get; private set; }

    public LayoutService()
    {
        ConfigDirectory = ResolveConfigDirectory();
        ConfigPath = Path.Combine(ConfigDirectory, "layout.json");
        Config = Load();
    }

    private static string ResolveConfigDirectory()
    {
        string baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (File.Exists(Path.Combine(baseDir, "layout.json")))
            return baseDir;

        try
        {
            string? parentDir = Directory.GetParent(baseDir)?.FullName;
            if (!string.IsNullOrEmpty(parentDir) && File.Exists(Path.Combine(parentDir, "layout.json")))
                return parentDir;
        }
        catch
        {
        }

        if (IsDirectoryWritable(baseDir))
            return baseDir;

        string localAppData = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TahoeControlCenter");
        try { Directory.CreateDirectory(localAppData); } catch { }
        return localAppData;
    }

    private static bool IsDirectoryWritable(string dir)
    {
        try
        {
            string probe = Path.Combine(dir, $".write_probe_{Environment.ProcessId}.tmp");
            File.WriteAllText(probe, "ok");
            File.Delete(probe);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public ControlLayoutConfig Load()
    {
        try
        {
            if (File.Exists(ConfigPath))
            {
                var json = File.ReadAllText(ConfigPath);
                var cfg = JsonSerializer.Deserialize<ControlLayoutConfig>(json, JsonOpts);
                if (cfg != null)
                {
                    Normalize(cfg);
                    Config = cfg;
                    return cfg;
                }
            }
        }
        catch
        {
        }

        var def = CreateDefault();
        Config = def;
        Save();
        return def;
    }

    public static ControlLayoutConfig CreateDefault() => new();

    private static void Normalize(ControlLayoutConfig cfg)
    {
        cfg.PreferredNetworkAdapter ??= string.Empty;

        var validRows = new[] { "top_block", "row_focus_circles", "row_monitor_audio", "slider_display", "slider_sound" };
        cfg.RowOrder = cfg.RowOrder.Where(validRows.Contains).Distinct().ToList();
        foreach (var r in validRows)
        {
            if (!cfg.RowOrder.Contains(r))
                cfg.RowOrder.Add(r);
        }

        var all2x1 = new[] { "network", "bluetooth", "focus", "monitor", "audio" };
        var top = cfg.TopLeftPills.Where(all2x1.Contains).Distinct().ToList();
        var mid = cfg.MiddleRow2x1Pills.Where(x => all2x1.Contains(x) && !top.Contains(x)).Distinct().ToList();
        foreach (var p in all2x1)
        {
            if (!top.Contains(p) && !mid.Contains(p))
            {
                if (top.Count < 2) top.Add(p);
                else mid.Add(p);
            }
        }
        while (top.Count < 2 && mid.Count > 0)
        {
            top.Add(mid[0]);
            mid.RemoveAt(0);
        }
        while (top.Count > 2)
        {
            mid.Insert(0, top[^1]);
            top.RemoveAt(top.Count - 1);
        }
        cfg.TopLeftPills = top;
        cfg.MiddleRow2x1Pills = mid;

        var validCircles = new[] { "projection", "darkmode" };
        cfg.CircleButtons = cfg.CircleButtons.Where(validCircles.Contains).Distinct().ToList();
        foreach (var c in validCircles)
        {
            if (!cfg.CircleButtons.Contains(c))
                cfg.CircleButtons.Add(c);
        }

        cfg.BlurAmount = Math.Clamp(cfg.BlurAmount, 0.0, 100.0);
        cfg.SaturationPercent = Math.Clamp(cfg.SaturationPercent, 0, 250);
        cfg.LightOpacityPercent = Math.Clamp(cfg.LightOpacityPercent, 0, 100);
        cfg.DarkOpacityPercent = Math.Clamp(cfg.DarkOpacityPercent, 0, 100);
    }

    public void ResetGlassToDefault()
    {
        Config.BlurAmount = 0.0;
        Config.SaturationPercent = 200;
        Config.LightOpacityPercent = 0;
        Config.DarkOpacityPercent = 20;
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(ConfigDirectory);
            Normalize(Config);
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(Config, JsonOpts));
        }
        catch
        {
        }
    }

    public void ResetToDefault()
    {
        var pref = Config.PreferredNetworkAdapter;
        Config = CreateDefault();
        if (!string.IsNullOrWhiteSpace(pref))
            Config.PreferredNetworkAdapter = pref;
        Save();
    }

    public bool Swap2x1Pills(string idA, string idB)
    {
        if (idA == idB) return false;
        int topA = Config.TopLeftPills.IndexOf(idA);
        int topB = Config.TopLeftPills.IndexOf(idB);
        int midA = Config.MiddleRow2x1Pills.IndexOf(idA);
        int midB = Config.MiddleRow2x1Pills.IndexOf(idB);

        if (topA >= 0 && topB >= 0)
        {
            (Config.TopLeftPills[topA], Config.TopLeftPills[topB]) = (Config.TopLeftPills[topB], Config.TopLeftPills[topA]);
        }
        else if (midA >= 0 && midB >= 0)
        {
            (Config.MiddleRow2x1Pills[midA], Config.MiddleRow2x1Pills[midB]) = (Config.MiddleRow2x1Pills[midB], Config.MiddleRow2x1Pills[midA]);
        }
        else if (topA >= 0 && midB >= 0)
        {
            (Config.TopLeftPills[topA], Config.MiddleRow2x1Pills[midB]) = (Config.MiddleRow2x1Pills[midB], Config.TopLeftPills[topA]);
        }
        else if (midA >= 0 && topB >= 0)
        {
            (Config.MiddleRow2x1Pills[midA], Config.TopLeftPills[topB]) = (Config.TopLeftPills[topB], Config.MiddleRow2x1Pills[midA]);
        }
        else
        {
            return false;
        }

        Save();
        return true;
    }

    public bool SwapCircles(string idA, string idB)
    {
        if (idA == idB) return false;
        int a = Config.CircleButtons.IndexOf(idA);
        int b = Config.CircleButtons.IndexOf(idB);
        if (a < 0 || b < 0) return false;
        (Config.CircleButtons[a], Config.CircleButtons[b]) = (Config.CircleButtons[b], Config.CircleButtons[a]);
        Save();
        return true;
    }

    public void MoveRow(string sourceRowId, string targetRowId)
    {
        if (sourceRowId == targetRowId) return;
        int src = Config.RowOrder.IndexOf(sourceRowId);
        int dst = Config.RowOrder.IndexOf(targetRowId);
        if (src < 0 || dst < 0) return;
        Config.RowOrder.RemoveAt(src);
        Config.RowOrder.Insert(dst, sourceRowId);
        Save();
    }
}
