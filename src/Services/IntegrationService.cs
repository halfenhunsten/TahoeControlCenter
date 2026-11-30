using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using Microsoft.Win32;

namespace TahoeControlCenter.Services;

public static class IntegrationService
{
    public const string ScheduledTaskName = "TahoeControlCenter";

    public static bool IsAdministrator()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    public static bool TryHandleCliAction(string[] args, out int exitCode)
    {
        exitCode = 0;
        if (args.Length >= 3 && args[0].Equals("--integrate-mydock", StringComparison.OrdinalIgnoreCase))
        {
            exitCode = ApplyMyDockIni(args[1], args[2], revert: false) ? 0 : 1;
            return true;
        }
        if (args.Length >= 3 && args[0].Equals("--revert-mydock", StringComparison.OrdinalIgnoreCase))
        {
            exitCode = ApplyMyDockIni(args[1], args[2], revert: true) ? 0 : 1;
            return true;
        }
        if (args.Length >= 2 && args[0].Equals("--install-autostart", StringComparison.OrdinalIgnoreCase))
        {
            exitCode = RegisterScheduledTask(args[1]) ? 0 : 1;
            return true;
        }
        return false;
    }

    public static string? FindMyDockConfigPath()
    {
        // 1. Running process folder
        foreach (string procName in new[] { "Mydock", "Dock_64", "dock" })
        {
            try
            {
                foreach (var p in Process.GetProcessesByName(procName))
                {
                    string? exe = p.MainModule?.FileName;
                    if (!string.IsNullOrEmpty(exe))
                    {
                        string cfg = Path.Combine(Path.GetDirectoryName(exe)!, "config.ini");
                        if (File.Exists(cfg))
                            return cfg;
                    }
                }
            }
            catch
            {
            }
        }

        // 2. Steam Registry + libraryfolders.vdf
        var steamRoots = new List<string>();
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            string? sp = key?.GetValue("SteamPath") as string;
            if (!string.IsNullOrWhiteSpace(sp))
                steamRoots.Add(sp.Replace('/', Path.DirectorySeparatorChar));
        }
        catch
        {
        }

        foreach (string candidate in new[]
                 {
                     @"C:\Program Files (x86)\Steam",
                     @"C:\Program Files\Steam",
                     @"D:\SteamLibrary",
                     @"D:\Steam"
                 })
        {
            if (!steamRoots.Contains(candidate, StringComparer.OrdinalIgnoreCase))
                steamRoots.Add(candidate);
        }

        var libraries = new List<string>(steamRoots);
        foreach (string root in steamRoots)
        {
            string vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (!File.Exists(vdf)) continue;
            try
            {
                string content = File.ReadAllText(vdf);
                foreach (Match m in Regex.Matches(content, "\"path\"\\s+\"([^\"]+)\""))
                {
                    string lib = m.Groups[1].Value.Replace(@"\\", @"\").Replace('/', Path.DirectorySeparatorChar);
                    if (!libraries.Contains(lib, StringComparer.OrdinalIgnoreCase))
                        libraries.Add(lib);
                }
            }
            catch
            {
            }
        }

        foreach (string lib in libraries)
        {
            string ini = Path.Combine(lib, "steamapps", "common", "MyDockFinder", "config.ini");
            if (File.Exists(ini))
                return ini;
        }

        return null;
    }

    public static string? PromptForMyDockConfig()
    {
        var dlg = new OpenFileDialog
        {
            Title = Loc.T("Localizar config.ini do MyDockFinder", "Locate MyDockFinder config.ini"),
            Filter = "MyDockFinder config (config.ini)|config.ini|All files (*.*)|*.*",
            FileName = "config.ini"
        };
        return dlg.ShowDialog() == true ? dlg.FileName : null;
    }

    public static bool IntegrateMyDockFinderInteractive(string? targetExePath = null, bool silentIfCancelled = false)
    {
        string? configIni = FindMyDockConfigPath();
        if (string.IsNullOrEmpty(configIni))
        {
            if (silentIfCancelled) return false;
            var ask = MessageBox.Show(
                Loc.T(
                    "MyDockFinder (config.ini) não foi encontrado automaticamente. Deseja selecionar a pasta/arquivo config.ini manualmente?",
                    "MyDockFinder (config.ini) was not found automatically. Would you like to browse for config.ini manually?"),
                "Tahoe Control Center",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (ask != MessageBoxResult.Yes)
                return false;
            configIni = PromptForMyDockConfig();
            if (string.IsNullOrEmpty(configIni))
                return false;
        }

        string exePath = targetExePath ?? Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TahoeControlCenter.exe");
        bool ok = RunApplyOrElevate(configIni, exePath, revert: false);
        if (ok && targetExePath == null)
        {
            MessageBox.Show(
                Loc.T(
                    $"MyDockFinder integrado com sucesso!\n\nArquivo atualizado:\n{configIni}\n\nReinicie o MyDockFinder para que o novo ícone apareça na barra do MyFinder.",
                    $"MyDockFinder integrated successfully!\n\nUpdated file:\n{configIni}\n\nPlease restart MyDockFinder so the new icon appears in MyFinder."),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        else if (!ok)
        {
            MessageBox.Show(
                Loc.T(
                    "Não foi possível modificar o config.ini do MyDockFinder (permissão negada ou erro de gravação).",
                    "Could not modify MyDockFinder config.ini (permission denied or write error)."),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
        return ok;
    }

    public static bool RevertMyDockFinderInteractive()
    {
        string? configIni = FindMyDockConfigPath() ?? PromptForMyDockConfig();
        if (string.IsNullOrEmpty(configIni))
            return false;

        string exePath = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TahoeControlCenter.exe");
        bool ok = RunApplyOrElevate(configIni, exePath, revert: true);
        if (ok)
        {
            MessageBox.Show(
                Loc.T(
                    "Integração revertida: a Central de Controle original do MyDockFinder foi reativada (systemcontrol=1).\n\nReinicie o MyDockFinder para aplicar.",
                    "Integration reverted: MyDockFinder's built-in Control Center has been restored (systemcontrol=1).\n\nRestart MyDockFinder to apply."),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
        }
        return ok;
    }

    private static bool RunApplyOrElevate(string configIni, string exePath, bool revert)
    {
        if (ApplyMyDockIni(configIni, exePath, revert))
            return true;

        if (!IsAdministrator())
        {
            string self = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TahoeControlCenter.exe");
            string flag = revert ? "--revert-mydock" : "--integrate-mydock";
            try
            {
                var psi = new ProcessStartInfo(self, $"{flag} \"{configIni}\" \"{exePath}\"")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(15000);
                return p?.ExitCode == 0;
            }
            catch
            {
                return false;
            }
        }
        return false;
    }

    public static bool ApplyMyDockIni(string configIniPath, string exePath, bool revert)
    {
        try
        {
            if (!File.Exists(configIniPath))
                return false;

            string bakPath = configIniPath + ".bak";
            if (!File.Exists(bakPath))
                File.Copy(configIniPath, bakPath, overwrite: false);

            var enc = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var lines = File.ReadAllLines(configIniPath, Encoding.UTF8).ToList();
            string exeKey = exePath.Trim().ToLowerInvariant();
            string exeFileName = Path.GetFileName(exeKey);

            // Detect line endings & section offsets
            var updated = new List<string>(lines.Count + 4);
            string currentSection = string.Empty;
            bool sawFinder = false;
            bool sawSystray = false;
            bool wroteFinderEntry = false;
            bool wroteSystrayEntry = false;
            bool updatedSysControl = false;

            void FlushSectionIfNeeded(string closingSection)
            {
                if (revert) return;
                if (closingSection.Equals("finder", StringComparison.OrdinalIgnoreCase) && !wroteFinderEntry)
                {
                    updated.Add($"{exeKey}=2");
                    wroteFinderEntry = true;
                }
                else if (closingSection.Equals("systray", StringComparison.OrdinalIgnoreCase) && !wroteSystrayEntry)
                {
                    updated.Add($"{exeKey}=1");
                    wroteSystrayEntry = true;
                }
            }

            foreach (string line in lines)
            {
                string trimmed = line.Trim();
                if (trimmed.StartsWith("[") && trimmed.EndsWith("]"))
                {
                    FlushSectionIfNeeded(currentSection);
                    currentSection = trimmed[1..^1].Trim();
                    if (currentSection.Equals("finder", StringComparison.OrdinalIgnoreCase)) sawFinder = true;
                    if (currentSection.Equals("systray", StringComparison.OrdinalIgnoreCase)) sawSystray = true;
                    updated.Add(line);
                    continue;
                }

                int eq = line.IndexOf('=');
                if (eq > 0)
                {
                    string key = line[..eq].Trim();
                    if (key.Equals("systemcontrol", StringComparison.OrdinalIgnoreCase))
                    {
                        updated.Add(revert ? "systemcontrol=1" : "systemcontrol=0");
                        updatedSysControl = true;
                        continue;
                    }

                    bool isMatchingExeKey =
                        key.Equals(exeKey, StringComparison.OrdinalIgnoreCase) ||
                        key.EndsWith("\\" + exeFileName, StringComparison.OrdinalIgnoreCase);

                    if (isMatchingExeKey &&
                        (currentSection.Equals("finder", StringComparison.OrdinalIgnoreCase) ||
                         currentSection.Equals("systray", StringComparison.OrdinalIgnoreCase)))
                    {
                        if (revert)
                            continue;

                        if (currentSection.Equals("finder", StringComparison.OrdinalIgnoreCase))
                        {
                            updated.Add($"{exeKey}=2");
                            wroteFinderEntry = true;
                        }
                        else
                        {
                            updated.Add($"{exeKey}=1");
                            wroteSystrayEntry = true;
                        }
                        continue;
                    }
                }

                updated.Add(line);
            }

            FlushSectionIfNeeded(currentSection);

            if (!revert)
            {
                if (!updatedSysControl)
                    updated.Add("systemcontrol=0");
                if (!sawFinder)
                {
                    updated.Add(string.Empty);
                    updated.Add("[finder]");
                    updated.Add($"{exeKey}=2");
                }
                if (!sawSystray)
                {
                    updated.Add(string.Empty);
                    updated.Add("[systray]");
                    updated.Add($"{exeKey}=1");
                }
            }

            File.WriteAllLines(configIniPath, updated, enc);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public static bool InstallAutoStartInteractive(string? targetExePath = null, bool showConfirmation = true)
    {
        string exePath = targetExePath ?? Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TahoeControlCenter.exe");
        bool ok;
        if (IsAdministrator())
        {
            ok = RegisterScheduledTask(exePath);
        }
        else
        {
            try
            {
                string self = Environment.ProcessPath ?? exePath;
                var psi = new ProcessStartInfo(self, $"--install-autostart \"{exePath}\"")
                {
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Hidden
                };
                using var p = Process.Start(psi);
                p?.WaitForExit(15000);
                ok = p?.ExitCode == 0;
            }
            catch
            {
                ok = false;
            }
        }

        if (showConfirmation)
        {
            MessageBox.Show(
                ok
                    ? Loc.T(
                        $"Início automático (Admin) configurado!\n\nExecutável:\n{exePath}",
                        $"Auto-start (Admin) configured successfully!\n\nExecutable:\n{exePath}")
                    : Loc.T(
                        "Não foi possível configurar o início automático.",
                        "Could not configure auto-start."),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                ok ? MessageBoxImage.Information : MessageBoxImage.Warning);
        }
        return ok;
    }

    public static bool RegisterScheduledTask(string exePath)
    {
        try
        {
            string workDir = Path.GetDirectoryName(exePath) ?? AppContext.BaseDirectory;
            string escExe = exePath.Replace("'", "''");
            string escDir = workDir.Replace("'", "''");
            string script = $@"
$ErrorActionPreference = 'Stop'
Unregister-ScheduledTask -TaskName '{ScheduledTaskName}' -Confirm:$false -ErrorAction SilentlyContinue
$action = New-ScheduledTaskAction -Execute '{escExe}' -WorkingDirectory '{escDir}'
$trigger = New-ScheduledTaskTrigger -AtLogOn
$principal = New-ScheduledTaskPrincipal -UserId ([System.Security.Principal.WindowsIdentity]::GetCurrent().Name) -LogonType Interactive -RunLevel Highest
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 0) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName '{ScheduledTaskName}' -Action $action -Trigger $trigger -Principal $principal -Settings $settings -Force | Out-Null
";
            var psi = new ProcessStartInfo("powershell.exe",
                "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command -")
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using var p = Process.Start(psi);
            if (p == null) return false;
            p.StandardInput.Write(script);
            p.StandardInput.Close();
            p.WaitForExit(12000);
            return p.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }

    public static bool InstallToLocalAppDataInteractive(LayoutService layout)
    {
        string localRoot = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "TahoeControlCenter");
        string targetBin = Path.Combine(localRoot, "bin");
        string currentExe = Environment.ProcessPath ?? Path.Combine(AppContext.BaseDirectory, "TahoeControlCenter.exe");
        string exeName = Path.GetFileName(currentExe);
        string targetExe = Path.Combine(targetBin, exeName);

        if (string.Equals(
                Path.GetFullPath(Path.GetDirectoryName(currentExe)!).TrimEnd('\\'),
                Path.GetFullPath(targetBin).TrimEnd('\\'),
                StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(
                Loc.T(
                    $"O programa já está instalado em:\n{targetBin}",
                    $"Tahoe Control Center is already installed at:\n{targetBin}"),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return false;
        }

        var confirm = MessageBox.Show(
            Loc.T(
                $"Isso copiará o programa para:\n{targetBin}\n\ne configurará o início automático (Admin). Deseja continuar?",
                $"This will install Tahoe Control Center into:\n{targetBin}\n\nand configure auto-start (Admin). Continue?"),
            "Tahoe Control Center",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return false;

        try
        {
            Directory.CreateDirectory(targetBin);
            string srcDir = Path.GetDirectoryName(currentExe)!;
            foreach (string file in Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories))
            {
                string rel = Path.GetRelativePath(srcDir, file);
                if (rel.Equals("layout.json", StringComparison.OrdinalIgnoreCase))
                    continue;
                string dest = Path.Combine(targetBin, rel);
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, overwrite: true);
            }

            if (File.Exists(layout.ConfigPath))
                File.Copy(layout.ConfigPath, Path.Combine(localRoot, "layout.json"), overwrite: true);

            InstallAutoStartInteractive(targetExe, showConfirmation: false);

            string? myDock = FindMyDockConfigPath();
            if (!string.IsNullOrEmpty(myDock))
            {
                var updDock = MessageBox.Show(
                    Loc.T(
                        "MyDockFinder encontrado! Deseja integrar/atualizar o atalho do MyFinder para a pasta instalada?",
                        "MyDockFinder was detected! Would you like to integrate/update the MyFinder icon for the installed location?"),
                    "Tahoe Control Center",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Question);
                if (updDock == MessageBoxResult.Yes)
                    IntegrateMyDockFinderInteractive(targetExe, silentIfCancelled: true);
            }

            Process.Start(new ProcessStartInfo(targetExe)
            {
                WorkingDirectory = targetBin,
                UseShellExecute = true
            });

            MessageBox.Show(
                Loc.T(
                    $"Instalado e iniciado em:\n{targetExe}",
                    $"Installed and launched from:\n{targetExe}"),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                Loc.T($"Erro na instalação: {ex.Message}", $"Installation error: {ex.Message}"),
                "Tahoe Control Center",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            return false;
        }
    }
}
