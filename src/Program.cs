using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Classroom Wallpaper Reset")]
[assembly: AssemblyDescription("Automatically restores default classroom wallpapers on startup/logon with Lock/Unlock inspection controls.")]
[assembly: AssemblyProduct("Classroom Wallpaper Reset")]
[assembly: AssemblyCopyright("Copyright (c) 2026 preetham")]
[assembly: AssemblyVersion("1.1.0.0")]
[assembly: AssemblyFileVersion("1.1.0.0")]

namespace ClassroomWallpaperReset
{
    internal static class Program
    {
        private const string AppName = "ClassroomWallpaperReset";
        internal const string AppTitle = "Classroom Wallpaper Reset";
        internal const string AppVersion = "1.1.0";
        private const string RunValueName = "ClassroomWallpaperReset";
        private const string TaskName = "ClassroomWallpaperReset";

        private const string RunSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string PolicySubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop";
        private const string SystemPolicySubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System";
        private const string PersonalizationPolicySubKey = @"SOFTWARE\Policies\Microsoft\Windows\Personalization";

        private const string ResourceSource = "ClassroomWallpaperReset.Source.Program.cs";
        private const string ResourceManifest = "ClassroomWallpaperReset.Source.app.manifest";
        private const string ResourceIcon = "ClassroomWallpaperReset.Source.app.ico";
        private const string ResourceConfig = "ClassroomWallpaperReset.Embedded.config.ini";
        private const string ResourceWallpaper = "ClassroomWallpaperReset.Embedded.wallpaper";

        private const long MaxLogSizeBytes = 256 * 1024;
        private const int ATTACH_PARENT_PROCESS = -1;

        private static readonly string MachineProgramDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            AppName);

        private static readonly string MachineDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            AppName);

        private static readonly string UserDataDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            AppName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool SystemParametersInfo(int uAction, int uParam, string lpvParam, int fuWinIni);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindWindow(string lpClassName, string lpWindowName);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr SendMessageTimeout(
            IntPtr hWnd,
            uint msg,
            UIntPtr wParam,
            string lParam,
            uint fuFlags,
            uint uTimeout,
            out UIntPtr lpdwResult);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool AttachConsole(int dwProcessId);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FreeConsole();

        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;
        private const uint WM_SETTINGCHANGE = 0x001A;
        private const uint SMTO_ABORTIFHUNG = 0x0002;
        private static readonly IntPtr HWND_BROADCAST = new IntPtr(0xFFFF);

        [STAThread]
        private static int Main(string[] args)
        {
            if (args != null && args.Length > 0)
            {
                return HandleCli(args);
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);

            BundledConfig bundle = LoadBundledConfig();
            if (bundle != null)
            {
                Application.Run(new SetupWizardForm(bundle));
            }
            else
            {
                Application.Run(new MainForm());
            }

            return 0;
        }

        private static string GetHelpText()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine(AppTitle + " v" + AppVersion);
            sb.AppendLine();
            sb.AppendLine("Usage:");
            sb.AppendLine("  ClassroomWallpaperReset.exe --install [options]");
            sb.AppendLine("  ClassroomWallpaperReset.exe --uninstall [--no-self-delete]");
            sb.AppendLine("  ClassroomWallpaperReset.exe --apply");
            sb.AppendLine("  ClassroomWallpaperReset.exe --lock-policy [--all-users|--current-user] [--enforce-policy] [--lock-screen]");
            sb.AppendLine("  ClassroomWallpaperReset.exe --unlock-policy");
            sb.AppendLine("  ClassroomWallpaperReset.exe --open-settings");
            sb.AppendLine("  ClassroomWallpaperReset.exe --build-installer --out <setup.exe> [options]");
            sb.AppendLine("  ClassroomWallpaperReset.exe --help");
            sb.AppendLine();
            sb.AppendLine("Options:");
            sb.AppendLine("  --image <path>         Path to wallpaper image (.jpg, .jpeg, .png, .bmp)");
            sb.AppendLine("  --style <style>        Fill | Fit | Stretch | Tile | Center | Span");
            sb.AppendLine("  --all-users            Install/lock machine-wide (requires Admin)");
            sb.AppendLine("  --current-user         Install/lock for current user only");
            sb.AppendLine("  --lock / --unlock      Enable/disable NoChangingWallPaper Settings lock");
            sb.AppendLine("  --enforce-policy       Also enforce wallpaper via Group Policy (All Users)");
            sb.AppendLine("  --no-enforce-policy    Do not set Group Policy wallpaper values");
            sb.AppendLine("  --lock-screen          Also lock Lock Screen changes (All Users)");
            sb.AppendLine("  --no-lock-screen       Do not lock Lock Screen changes");
            sb.AppendLine("  --task-scheduler       Also add logon/unlock Scheduled Task (All Users)");
            sb.AppendLine("  --no-task-scheduler    Use Run key only (default)");
            sb.AppendLine("  --out <path>           Output path for --build-installer");
            sb.AppendLine("  --quiet                Suppress all message boxes");
            sb.AppendLine("  --silent-success       Suppress success message boxes only");
            sb.AppendLine("  --no-self-delete       Do not schedule install folder removal on exit");
            return sb.ToString();
        }

        private static void WriteCliOutput(string message, bool isError, bool quiet)
        {
            bool attached = false;
            try
            {
                attached = AttachConsole(ATTACH_PARENT_PROCESS);
                if (attached)
                {
                    if (isError)
                    {
                        Console.Error.WriteLine(message);
                    }
                    else
                    {
                        Console.WriteLine(message);
                    }
                }
            }
            catch
            {
            }
            finally
            {
                if (attached)
                {
                    try { FreeConsole(); } catch { }
                }
            }

            if (!quiet && !attached)
            {
                MessageBox.Show(
                    message,
                    AppTitle,
                    MessageBoxButtons.OK,
                    isError ? MessageBoxIcon.Error : MessageBoxIcon.Information);
            }
        }

        private static int HandleCli(string[] args)
        {
            BundledConfig bundle = LoadBundledConfig();

            string mode = null;
            string imagePath = null;
            string outPath = null;
            string style = bundle != null ? bundle.Style : "Fill";
            bool allUsers = bundle != null ? bundle.AllUsers : IsAdministrator();
            bool lockWallpaper = bundle != null ? bundle.LockWallpaper : false;
            bool lockScreen = bundle != null ? bundle.LockScreen : false;
            bool enforcePolicy = bundle != null ? bundle.EnforcePolicy : false;
            bool useTaskScheduler = bundle != null ? bundle.UseTaskScheduler : false;
            bool quiet = false;
            bool silentSuccess = false;
            bool noSelfDelete = false;
            bool showHelp = false;

            List<string> errors = new List<string>();

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].Trim();
                string lower = arg.ToLowerInvariant();

                if (lower == "--help" || lower == "-h" || lower == "/?" || lower == "/help")
                {
                    showHelp = true;
                }
                else if (lower == "--apply" || lower == "/apply")
                {
                    mode = "apply";
                }
                else if (lower == "--install" || lower == "/install")
                {
                    mode = "install";
                }
                else if (lower == "--uninstall" || lower == "/uninstall")
                {
                    mode = "uninstall";
                }
                else if (lower == "--lock-policy" || lower == "/lock-policy")
                {
                    mode = "lock-policy";
                }
                else if (lower == "--unlock-policy" || lower == "/unlock-policy")
                {
                    mode = "unlock-policy";
                }
                else if (lower == "--open-settings" || lower == "/open-settings")
                {
                    mode = "open-settings";
                }
                else if (lower == "--build-installer" || lower == "/build-installer")
                {
                    mode = "build-installer";
                }
                else if (lower == "--all-users" || lower == "/all-users")
                {
                    allUsers = true;
                }
                else if (lower == "--current-user" || lower == "/current-user")
                {
                    allUsers = false;
                }
                else if (lower == "--lock" || lower == "/lock")
                {
                    lockWallpaper = true;
                }
                else if (lower == "--unlock" || lower == "/unlock")
                {
                    lockWallpaper = false;
                }
                else if (lower == "--lock-screen" || lower == "/lock-screen")
                {
                    lockScreen = true;
                }
                else if (lower == "--no-lock-screen" || lower == "/no-lock-screen")
                {
                    lockScreen = false;
                }
                else if (lower == "--enforce-policy" || lower == "/enforce-policy")
                {
                    enforcePolicy = true;
                }
                else if (lower == "--no-enforce-policy" || lower == "/no-enforce-policy")
                {
                    enforcePolicy = false;
                }
                else if (lower == "--task-scheduler" || lower == "/task-scheduler")
                {
                    useTaskScheduler = true;
                }
                else if (lower == "--no-task-scheduler" || lower == "/no-task-scheduler")
                {
                    useTaskScheduler = false;
                }
                else if (lower == "--quiet" || lower == "/quiet")
                {
                    quiet = true;
                }
                else if (lower == "--silent-success" || lower == "/silent-success")
                {
                    silentSuccess = true;
                }
                else if (lower == "--no-self-delete" || lower == "/no-self-delete")
                {
                    noSelfDelete = true;
                }
                else if (lower == "--image" || lower == "/image")
                {
                    if (i + 1 >= args.Length)
                    {
                        errors.Add("Missing value for " + arg + ".");
                    }
                    else
                    {
                        imagePath = args[++i];
                    }
                }
                else if (lower == "--style" || lower == "/style")
                {
                    if (i + 1 >= args.Length)
                    {
                        errors.Add("Missing value for " + arg + ".");
                    }
                    else
                    {
                        string parsedStyle;
                        if (!TryNormalizeStyle(args[++i], out parsedStyle))
                        {
                            errors.Add("Invalid --style value '" + args[i] + "'. Valid values: Fill, Fit, Stretch, Tile, Center, Span.");
                        }
                        else
                        {
                            style = parsedStyle;
                        }
                    }
                }
                else if (lower == "--out" || lower == "/out")
                {
                    if (i + 1 >= args.Length)
                    {
                        errors.Add("Missing value for " + arg + ".");
                    }
                    else
                    {
                        outPath = args[++i];
                    }
                }
                else
                {
                    errors.Add("Unknown argument: " + arg);
                }
            }

            if (showHelp)
            {
                WriteCliOutput(GetHelpText(), false, quiet);
                return 0;
            }

            if (errors.Count > 0)
            {
                string msg = string.Join(Environment.NewLine, errors.ToArray()) +
                    Environment.NewLine + Environment.NewLine + "Run with --help for usage.";
                Log("CLI argument error: " + msg.Replace(Environment.NewLine, " | "));
                WriteCliOutput(msg, true, quiet);
                return 2;
            }

            if (string.IsNullOrEmpty(mode))
            {
                string msg = "No action specified (e.g., --install, --apply, --uninstall). Run with --help for usage.";
                Log("CLI error: " + msg);
                WriteCliOutput(msg, true, quiet);
                return 2;
            }

            if (mode == "open-settings")
            {
                OpenBackgroundSettings();
                return 0;
            }

            if (mode == "apply")
            {
                WaitForExplorerShell(15000);

                try
                {
                    WallpaperConfig cfg = LoadActiveConfig();
                    if (cfg != null && !string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
                    {
                        ApplyWallpaper(cfg.ImagePath, cfg.Style);
                        Log("Applied active config wallpaper: " + cfg.ImagePath + " (" + cfg.Style + ")");
                        return 0;
                    }

                    if (bundle != null)
                    {
                        string persistentBundled = ExtractEmbeddedWallpaperToPersistent(bundle.ImageExt);
                        if (!string.IsNullOrEmpty(persistentBundled) && File.Exists(persistentBundled))
                        {
                            ApplyWallpaper(persistentBundled, bundle.Style);
                            Log("Applied persistent bundled wallpaper: " + persistentBundled + " (" + bundle.Style + ")");
                            return 0;
                        }
                    }

                    string fallback = FindWindowsDefaultWallpaper();
                    if (!string.IsNullOrEmpty(fallback))
                    {
                        ApplyWallpaper(fallback, "Fill");
                        Log("Applied Windows default fallback wallpaper: " + fallback);
                        return 0;
                    }

                    Log("Apply failed: no wallpaper image found.");
                    return 1;
                }
                catch (Exception ex)
                {
                    Log("Apply failed: " + ex.Message);
                    if (!quiet)
                    {
                        WriteCliOutput("Apply failed: " + ex.Message, true, quiet);
                    }
                    return 1;
                }
            }

            if (mode == "install")
            {
                string tempExtracted = null;
                try
                {
                    if (string.IsNullOrEmpty(imagePath))
                    {
                        if (bundle != null)
                        {
                            tempExtracted = ExtractEmbeddedWallpaperToTemp(bundle.ImageExt);
                            imagePath = tempExtracted;
                        }
                        else
                        {
                            imagePath = FindWindowsDefaultWallpaper();
                        }
                    }

                    if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
                    {
                        WriteCliOutput("Wallpaper image not found: " + (imagePath ?? "(none)"), true, quiet);
                        return 1;
                    }

                    Install(imagePath, style, allUsers, lockWallpaper, lockScreen, enforcePolicy, useTaskScheduler);
                    Log("Installed successfully (allUsers=" + allUsers + ", style=" + style +
                        ", lock=" + lockWallpaper + ", lockScreen=" + lockScreen +
                        ", enforcePolicy=" + enforcePolicy + ", taskScheduler=" + useTaskScheduler + ").");

                    if (!quiet && !silentSuccess)
                    {
                        WriteCliOutput("Startup wallpaper installed successfully.", false, quiet);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    Log("Install failed: " + ex.Message);
                    WriteCliOutput("Install failed: " + ex.Message, true, quiet);
                    return 1;
                }
                finally
                {
                    SafeDeleteFile(tempExtracted);
                }
            }

            if (mode == "uninstall")
            {
                try
                {
                    bool removedCurrentDir;
                    Uninstall(true, true, !noSelfDelete, out removedCurrentDir);
                    Log("Uninstalled successfully (selfDeleteScheduled=" + removedCurrentDir + ").");
                    if (!quiet && !silentSuccess)
                    {
                        WriteCliOutput("Startup wallpaper uninstalled.", false, quiet);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    Log("Uninstall failed: " + ex.Message);
                    WriteCliOutput("Uninstall failed: " + ex.Message, true, quiet);
                    return 1;
                }
            }

            if (mode == "lock-policy")
            {
                try
                {
                    LockPolicy(allUsers, lockScreen, enforcePolicy);
                    Log("Locked policy (allUsers=" + allUsers + ", lockScreen=" + lockScreen + ", enforcePolicy=" + enforcePolicy + ").");
                    if (!quiet && !silentSuccess)
                    {
                        WriteCliOutput("Windows Settings wallpaper policy locked.", false, quiet);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    Log("Lock policy failed: " + ex.Message);
                    WriteCliOutput("Failed to lock settings: " + ex.Message, true, quiet);
                    return 1;
                }
            }

            if (mode == "unlock-policy")
            {
                try
                {
                    UnlockPolicy();
                    Log("Unlocked policy.");
                    if (!quiet && !silentSuccess)
                    {
                        WriteCliOutput("Windows Settings wallpaper policy unlocked.", false, quiet);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    Log("Unlock policy failed: " + ex.Message);
                    WriteCliOutput("Failed to unlock settings: " + ex.Message, true, quiet);
                    return 1;
                }
            }

            if (mode == "build-installer")
            {
                try
                {
                    if (string.IsNullOrEmpty(imagePath))
                    {
                        imagePath = FindWindowsDefaultWallpaper();
                    }
                    if (string.IsNullOrEmpty(outPath))
                    {
                        throw new ArgumentException("Missing --out <path> for --build-installer.");
                    }

                    BuildSingleFileInstaller(
                        outPath,
                        imagePath,
                        style,
                        allUsers,
                        lockWallpaper,
                        lockScreen,
                        enforcePolicy,
                        useTaskScheduler);

                    if (!quiet && !silentSuccess)
                    {
                        WriteCliOutput("Single-file installer created at:\n" + outPath, false, quiet);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    Log("Build installer failed: " + ex.Message);
                    WriteCliOutput("Build installer failed: " + ex.Message, true, quiet);
                    return 1;
                }
            }

            return 2;
        }

        internal static void Log(string message)
        {
            try
            {
                Directory.CreateDirectory(UserDataDir);
                string logPath = Path.Combine(UserDataDir, "apply.log");

                if (File.Exists(logPath))
                {
                    FileInfo fi = new FileInfo(logPath);
                    if (fi.Length > MaxLogSizeBytes)
                    {
                        string oldLog = logPath + ".old";
                        if (File.Exists(oldLog)) File.Delete(oldLog);
                        File.Move(logPath, oldLog);
                    }
                }

                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " | " + message + Environment.NewLine;
                File.AppendAllText(logPath, line, Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static void WaitForExplorerShell(int timeoutMs)
        {
            try
            {
                int waited = 0;
                const int stepMs = 250;
                while (waited < timeoutMs)
                {
                    if (FindWindow("Shell_TrayWnd", null) != IntPtr.Zero)
                    {
                        // Small settle delay so Explorer finishes loading theme/Spotlight.
                        Thread.Sleep(400);
                        return;
                    }
                    Thread.Sleep(stepMs);
                    waited += stepMs;
                }
            }
            catch
            {
                Thread.Sleep(1000);
            }
        }

        private static void BroadcastSettingChange()
        {
            try
            {
                UIntPtr result;
                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Policy", SMTO_ABORTIFHUNG, 2000, out result);
                SendMessageTimeout(HWND_BROADCAST, WM_SETTINGCHANGE, UIntPtr.Zero, "Control Panel\\Desktop", SMTO_ABORTIFHUNG, 2000, out result);
            }
            catch
            {
            }
        }

        internal static void OpenBackgroundSettings()
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("ms-settings:personalization-background");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Could not open Windows Background Settings: " + ex.Message,
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        internal static bool IsAdministrator()
        {
            try
            {
                WindowsIdentity identity = WindowsIdentity.GetCurrent();
                WindowsPrincipal principal = new WindowsPrincipal(identity);
                return principal.IsInRole(WindowsBuiltInRole.Administrator);
            }
            catch
            {
                return false;
            }
        }

        internal static string FindWindowsDefaultWallpaper()
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] candidates = new string[]
            {
                Path.Combine(winDir, @"Web\Wallpaper\Windows\img0.jpg"),
                Path.Combine(winDir, @"Web\Wallpaper\Windows\img19.jpg"),
                Path.Combine(winDir, @"Web\Wallpaper\Theme1\img1.jpg"),
                Path.Combine(winDir, @"Web\Wallpaper\Spotlight\img14.jpg")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    return candidates[i];
                }
            }

            string webWallpaperDir = Path.Combine(winDir, @"Web\Wallpaper");
            if (Directory.Exists(webWallpaperDir))
            {
                string[] files = Directory.GetFiles(webWallpaperDir, "*.jpg", SearchOption.AllDirectories);
                if (files.Length > 0)
                {
                    return files[0];
                }
            }

            return string.Empty;
        }

        internal static bool TryNormalizeStyle(string raw, out string normalized)
        {
            normalized = "Fill";
            if (string.IsNullOrEmpty(raw))
            {
                return false;
            }

            switch (raw.Trim().ToLowerInvariant())
            {
                case "fill": normalized = "Fill"; return true;
                case "center": normalized = "Center"; return true;
                case "tile": normalized = "Tile"; return true;
                case "stretch": normalized = "Stretch"; return true;
                case "fit": normalized = "Fit"; return true;
                case "span": normalized = "Span"; return true;
                default: return false;
            }
        }

        internal static string NormalizeStyle(string raw)
        {
            string normalized;
            return TryNormalizeStyle(raw, out normalized) ? normalized : "Fill";
        }

        private static void GetStyleRegistryValues(string style, out string wallpaperStyle, out string tileWallpaper)
        {
            switch (NormalizeStyle(style))
            {
                case "Center":
                    wallpaperStyle = "0";
                    tileWallpaper = "0";
                    break;
                case "Tile":
                    wallpaperStyle = "0";
                    tileWallpaper = "1";
                    break;
                case "Stretch":
                    wallpaperStyle = "2";
                    tileWallpaper = "0";
                    break;
                case "Fit":
                    wallpaperStyle = "6";
                    tileWallpaper = "0";
                    break;
                case "Span":
                    wallpaperStyle = "22";
                    tileWallpaper = "0";
                    break;
                case "Fill":
                default:
                    wallpaperStyle = "10";
                    tileWallpaper = "0";
                    break;
            }
        }

        internal static void ApplyWallpaper(string imagePath, string style)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                throw new FileNotFoundException("Wallpaper image not found.", imagePath);
            }

            string wallpaperStyle;
            string tileWallpaper;
            GetStyleRegistryValues(style, out wallpaperStyle, out tileWallpaper);

            using (RegistryKey desktopKey = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop", true))
            {
                if (desktopKey != null)
                {
                    desktopKey.SetValue("WallpaperStyle", wallpaperStyle, RegistryValueKind.String);
                    desktopKey.SetValue("TileWallpaper", tileWallpaper, RegistryValueKind.String);
                    desktopKey.SetValue("Wallpaper", imagePath, RegistryValueKind.String);
                }
            }

            // Switch Slideshow/Spotlight back to Picture mode if active.
            using (RegistryKey bgKey = Registry.CurrentUser.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\Wallpapers"))
            {
                if (bgKey != null)
                {
                    bgKey.SetValue("BackgroundType", 0, RegistryValueKind.DWord);
                }
            }

            bool ok = SystemParametersInfo(
                SPI_SETDESKWALLPAPER,
                0,
                imagePath,
                SPIF_UPDATEINIFILE | SPIF_SENDCHANGE);

            if (!ok)
            {
                int err = Marshal.GetLastWin32Error();
                throw new InvalidOperationException("SystemParametersInfo failed with Win32 error " + err);
            }
        }

        internal static void Install(
            string sourceImagePath,
            string style,
            bool allUsers,
            bool lockWallpaper,
            bool lockScreen,
            bool enforcePolicy,
            bool useTaskScheduler)
        {
            if (allUsers && !IsAdministrator())
            {
                throw new UnauthorizedAccessException("Administrator privileges are required to install for All Users.");
            }

            if (!allUsers)
            {
                lockScreen = false;
                enforcePolicy = false;
                useTaskScheduler = false;
            }

            string normalizedStyle = NormalizeStyle(style);
            string exeDir = allUsers ? MachineProgramDir : UserDataDir;
            string dataDir = allUsers ? MachineDataDir : UserDataDir;

            Directory.CreateDirectory(exeDir);
            Directory.CreateDirectory(dataDir);

            string currentExe = Process.GetCurrentProcess().MainModule.FileName;
            string targetExe = Path.Combine(exeDir, AppName + ".exe");
            if (!string.Equals(Path.GetFullPath(currentExe), Path.GetFullPath(targetExe), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(currentExe, targetExe, true);
            }

            string ext = Path.GetExtension(sourceImagePath);
            if (string.IsNullOrEmpty(ext)) ext = ".jpg";
            string targetImage = Path.Combine(dataDir, "default_wallpaper" + ext.ToLowerInvariant());
            string fullSource = Path.GetFullPath(sourceImagePath);
            string fullTarget = Path.GetFullPath(targetImage);

            // Remove stale default_wallpaper.* files when switching formats (e.g. .jpg -> .png).
            try
            {
                foreach (string existing in Directory.GetFiles(dataDir, "default_wallpaper.*"))
                {
                    string fullExisting = Path.GetFullPath(existing);
                    if (!string.Equals(fullExisting, fullTarget, StringComparison.OrdinalIgnoreCase) &&
                        !string.Equals(fullExisting, fullSource, StringComparison.OrdinalIgnoreCase))
                    {
                        try { File.Delete(existing); } catch { }
                    }
                }
            }
            catch
            {
            }

            if (!string.Equals(fullSource, fullTarget, StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourceImagePath, targetImage, true);
            }

            string configPath = Path.Combine(dataDir, "config.ini");
            SaveConfig(configPath, new WallpaperConfig
            {
                ImagePath = targetImage,
                Style = normalizedStyle,
                LockWallpaper = lockWallpaper,
                LockScreen = lockScreen,
                EnforcePolicy = enforcePolicy,
                UseTaskScheduler = useTaskScheduler
            });

            string runCmd = "\"" + targetExe + "\" --apply";
            RegistryHive hive = allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (RegistryKey runKey = baseKey.CreateSubKey(RunSubKey))
            {
                runKey.SetValue(RunValueName, runCmd, RegistryValueKind.String);
            }

            if (allUsers)
            {
                if (useTaskScheduler)
                {
                    RegisterScheduledTask(targetExe);
                }
                else
                {
                    RemoveScheduledTask();
                }
            }

            // Apply wallpaper BEFORE locking policy so any pre-existing policy won't interfere.
            try
            {
                SetWallpaperLock(hive, false);
                if (allUsers)
                {
                    SetGpoWallpaperPolicy(null, null);
                }
            }
            catch
            {
            }

            ApplyWallpaper(targetImage, normalizedStyle);

            SetWallpaperLock(hive, lockWallpaper);
            if (allUsers)
            {
                SetLockScreenLock(lockScreen);
                SetGpoWallpaperPolicy(enforcePolicy ? targetImage : null, enforcePolicy ? normalizedStyle : null);
            }

            BroadcastSettingChange();
        }

        internal static void Uninstall(bool removeAllUsers, bool removeCurrentUser, bool scheduleSelfDelete, out bool selfDeleteScheduled)
        {
            selfDeleteScheduled = false;
            string currentExe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName);
            List<string> deferredDirs = new List<string>();

            if (removeAllUsers && IsAdministrator())
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                {
                    using (RegistryKey runKey = baseKey.OpenSubKey(RunSubKey, true))
                    {
                        if (runKey != null) runKey.DeleteValue(RunValueName, false);
                    }
                    SetWallpaperLock(RegistryHive.LocalMachine, false);
                }

                SetLockScreenLock(false);
                SetGpoWallpaperPolicy(null, null);
                RemoveScheduledTask();

                SafeDeleteDirectory(MachineDataDir, currentExe, deferredDirs);
                SafeDeleteDirectory(MachineProgramDir, currentExe, deferredDirs);
            }

            if (removeCurrentUser)
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
                {
                    using (RegistryKey runKey = baseKey.OpenSubKey(RunSubKey, true))
                    {
                        if (runKey != null) runKey.DeleteValue(RunValueName, false);
                    }
                    SetWallpaperLock(RegistryHive.CurrentUser, false);
                }

                SafeDeleteDirectory(UserDataDir, currentExe, deferredDirs);
            }

            BroadcastSettingChange();

            if (scheduleSelfDelete && deferredDirs.Count > 0)
            {
                selfDeleteScheduled = ScheduleDeferredDirectoryDelete(deferredDirs);
            }
        }

        private static bool ScheduleDeferredDirectoryDelete(List<string> dirs)
        {
            try
            {
                StringBuilder cmds = new StringBuilder();
                foreach (string dir in dirs)
                {
                    string safeDir = dir.Replace("\"", "");
                    if (cmds.Length > 0) cmds.Append(" & ");
                    // Retry up to ~20s while the parent/UI process finishes exiting.
                    cmds.Append("for /L %i in (1,1,20) do (if exist \"" + safeDir + "\" (ping -n 2 127.0.0.1 >nul & rmdir /s /q \"" + safeDir + "\" >nul 2>&1))");
                }

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = "cmd.exe";
                psi.Arguments = "/c \"" + cmds.ToString() + "\"";
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.WindowStyle = ProcessWindowStyle.Hidden;
                Process.Start(psi);
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void RegisterScheduledTask(string targetExe)
        {
            string xmlPath = Path.Combine(Path.GetTempPath(), AppName + "_task_" + Guid.NewGuid().ToString("N") + ".xml");
            try
            {
                string escapedExe = System.Security.SecurityElement.Escape(targetExe);
                string taskXml =
                    "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n" +
                    "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n" +
                    "  <RegistrationInfo>\r\n" +
                    "    <Description>Restores default classroom wallpaper on logon and workstation unlock.</Description>\r\n" +
                    "  </RegistrationInfo>\r\n" +
                    "  <Triggers>\r\n" +
                    "    <LogonTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "      <Delay>PT2S</Delay>\r\n" +
                    "    </LogonTrigger>\r\n" +
                    "    <SessionStateChangeTrigger>\r\n" +
                    "      <Enabled>true</Enabled>\r\n" +
                    "      <StateChange>SessionUnlock</StateChange>\r\n" +
                    "      <Delay>PT1S</Delay>\r\n" +
                    "    </SessionStateChangeTrigger>\r\n" +
                    "  </Triggers>\r\n" +
                    "  <Principals>\r\n" +
                    "    <Principal id=\"Author\">\r\n" +
                    "      <GroupId>S-1-5-32-545</GroupId>\r\n" +
                    "      <RunLevel>LeastPrivilege</RunLevel>\r\n" +
                    "    </Principal>\r\n" +
                    "  </Principals>\r\n" +
                    "  <Settings>\r\n" +
                    "    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n" +
                    "    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n" +
                    "    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n" +
                    "    <AllowHardTerminate>true</AllowHardTerminate>\r\n" +
                    "    <StartWhenAvailable>true</StartWhenAvailable>\r\n" +
                    "    <ExecutionTimeLimit>PT1M</ExecutionTimeLimit>\r\n" +
                    "    <Enabled>true</Enabled>\r\n" +
                    "  </Settings>\r\n" +
                    "  <Actions Context=\"Author\">\r\n" +
                    "    <Exec>\r\n" +
                    "      <Command>\"" + escapedExe + "\"</Command>\r\n" +
                    "      <Arguments>--apply --quiet</Arguments>\r\n" +
                    "    </Exec>\r\n" +
                    "  </Actions>\r\n" +
                    "</Task>\r\n";

                File.WriteAllText(xmlPath, taskXml, Encoding.Unicode);

                string output;
                int code = RunHiddenProcess("schtasks.exe", "/Create /F /TN \"" + TaskName + "\" /XML \"" + xmlPath + "\"", out output);
                if (code != 0)
                {
                    throw new InvalidOperationException("schtasks.exe failed (exit " + code + "): " + output);
                }
            }
            finally
            {
                SafeDeleteFile(xmlPath);
            }
        }

        private static void RemoveScheduledTask()
        {
            try
            {
                string output;
                RunHiddenProcess("schtasks.exe", "/Delete /F /TN \"" + TaskName + "\"", out output);
            }
            catch
            {
            }
        }

        private static bool IsScheduledTaskInstalled()
        {
            try
            {
                string output;
                return RunHiddenProcess("schtasks.exe", "/Query /TN \"" + TaskName + "\"", out output) == 0;
            }
            catch
            {
                return false;
            }
        }

        private static int RunHiddenProcess(string fileName, string arguments, out string combinedOutput)
        {
            ProcessStartInfo psi = new ProcessStartInfo();
            psi.FileName = fileName;
            psi.Arguments = arguments;
            psi.UseShellExecute = false;
            psi.RedirectStandardOutput = true;
            psi.RedirectStandardError = true;
            psi.CreateNoWindow = true;

            using (Process p = Process.Start(psi))
            {
                string stdout = p.StandardOutput.ReadToEnd();
                string stderr = p.StandardError.ReadToEnd();
                p.WaitForExit();
                combinedOutput = (stdout + " " + stderr).Trim();
                return p.ExitCode;
            }
        }

        internal static void LockPolicy(bool allUsers, bool lockScreen, bool enforcePolicy)
        {
            if (allUsers)
            {
                if (!IsAdministrator())
                {
                    throw new UnauthorizedAccessException("Administrator privileges are required to lock policy for All Users.");
                }
                SetWallpaperLock(RegistryHive.LocalMachine, true);
                SetLockScreenLock(lockScreen);

                string cfgPath = Path.Combine(MachineDataDir, "config.ini");
                if (enforcePolicy && File.Exists(cfgPath))
                {
                    WallpaperConfig cfg = LoadConfig(cfgPath);
                    if (!string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
                    {
                        SetGpoWallpaperPolicy(cfg.ImagePath, cfg.Style);
                    }
                }
                else if (!enforcePolicy)
                {
                    SetGpoWallpaperPolicy(null, null);
                }

                SyncConfigLockFlags(cfgPath, true, lockScreen, enforcePolicy);
            }
            else
            {
                SetWallpaperLock(RegistryHive.CurrentUser, true);
                SyncConfigLockFlags(Path.Combine(UserDataDir, "config.ini"), true, false, false);
            }

            BroadcastSettingChange();
        }

        internal static void UnlockCurrentUserPolicy()
        {
            SetWallpaperLock(RegistryHive.CurrentUser, false);
            SyncConfigLockFlags(Path.Combine(UserDataDir, "config.ini"), false, null, null);
            BroadcastSettingChange();
        }

        internal static void UnlockPolicy()
        {
            UnlockCurrentUserPolicy();

            if (IsAdministrator())
            {
                SetWallpaperLock(RegistryHive.LocalMachine, false);
                SetLockScreenLock(false);
                SetGpoWallpaperPolicy(null, null);
                SyncConfigLockFlags(Path.Combine(MachineDataDir, "config.ini"), false, false, false);
                BroadcastSettingChange();
            }
        }

        private static void SyncConfigLockFlags(string configPath, bool? lockIt, bool? lockScreen, bool? enforcePolicy)
        {
            try
            {
                if (File.Exists(configPath))
                {
                    WallpaperConfig cfg = LoadConfig(configPath);
                    if (lockIt.HasValue) cfg.LockWallpaper = lockIt.Value;
                    if (lockScreen.HasValue) cfg.LockScreen = lockScreen.Value;
                    if (enforcePolicy.HasValue) cfg.EnforcePolicy = enforcePolicy.Value;
                    SaveConfig(configPath, cfg);
                }
            }
            catch
            {
            }
        }

        private static void SetWallpaperLock(RegistryHive hive, bool lockIt)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            {
                if (lockIt)
                {
                    using (RegistryKey policyKey = baseKey.CreateSubKey(PolicySubKey))
                    {
                        policyKey.SetValue("NoChangingWallPaper", 1, RegistryValueKind.DWord);
                    }
                }
                else
                {
                    using (RegistryKey policyKey = baseKey.OpenSubKey(PolicySubKey, true))
                    {
                        if (policyKey != null)
                        {
                            policyKey.DeleteValue("NoChangingWallPaper", false);
                        }
                    }
                }
            }
        }

        private static void SetLockScreenLock(bool lockIt)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                if (lockIt)
                {
                    using (RegistryKey policyKey = baseKey.CreateSubKey(PersonalizationPolicySubKey))
                    {
                        policyKey.SetValue("NoChangingLockScreen", 1, RegistryValueKind.DWord);
                    }
                }
                else
                {
                    using (RegistryKey policyKey = baseKey.OpenSubKey(PersonalizationPolicySubKey, true))
                    {
                        if (policyKey != null)
                        {
                            policyKey.DeleteValue("NoChangingLockScreen", false);
                        }
                    }
                }
            }
        }

        private static void SetGpoWallpaperPolicy(string imagePath, string style)
        {
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            {
                if (!string.IsNullOrEmpty(imagePath))
                {
                    string wallpaperStyle;
                    string tileWallpaper;
                    GetStyleRegistryValues(style, out wallpaperStyle, out tileWallpaper);
                    // GPO WallpaperStyle codes: 0=Center, 1=Tile, 2=Stretch, 3=Fit, 4=Fill, 5=Span
                    string gpoStyle = "4";
                    switch (NormalizeStyle(style))
                    {
                        case "Center": gpoStyle = "0"; break;
                        case "Tile": gpoStyle = "1"; break;
                        case "Stretch": gpoStyle = "2"; break;
                        case "Fit": gpoStyle = "3"; break;
                        case "Span": gpoStyle = "5"; break;
                        default: gpoStyle = "4"; break;
                    }

                    using (RegistryKey sysKey = baseKey.CreateSubKey(SystemPolicySubKey))
                    {
                        sysKey.SetValue("Wallpaper", imagePath, RegistryValueKind.String);
                        sysKey.SetValue("WallpaperStyle", gpoStyle, RegistryValueKind.String);
                    }
                }
                else
                {
                    using (RegistryKey sysKey = baseKey.OpenSubKey(SystemPolicySubKey, true))
                    {
                        if (sysKey != null)
                        {
                            sysKey.DeleteValue("Wallpaper", false);
                            sysKey.DeleteValue("WallpaperStyle", false);
                        }
                    }
                }
            }
        }

        private static bool IsHiveDwordEnabled(RegistryHive hive, string subKey, string valueName)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(subKey, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue(valueName);
                        if (val != null)
                        {
                            int num;
                            if (int.TryParse(val.ToString(), out num))
                            {
                                return num == 1;
                            }
                        }
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static bool IsGpoWallpaperEnforced()
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = baseKey.OpenSubKey(SystemPolicySubKey, false))
                {
                    if (key != null)
                    {
                        object val = key.GetValue("Wallpaper");
                        return val != null && !string.IsNullOrEmpty(val.ToString());
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        internal static InstallStatus GetInstallStatus()
        {
            InstallStatus status = new InstallStatus();

            using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
            using (RegistryKey run = hklm.OpenSubKey(RunSubKey, false))
            {
                if (run != null && run.GetValue(RunValueName) != null)
                {
                    status.InstalledAllUsers = true;
                }
            }

            using (RegistryKey hkcu = RegistryKey.OpenBaseKey(RegistryHive.CurrentUser, RegistryView.Registry64))
            using (RegistryKey run = hkcu.OpenSubKey(RunSubKey, false))
            {
                if (run != null && run.GetValue(RunValueName) != null)
                {
                    status.InstalledCurrentUser = true;
                }
            }

            status.TaskInstalled = IsScheduledTaskInstalled();
            status.PolicyLockedAllUsers = IsHiveDwordEnabled(RegistryHive.LocalMachine, PolicySubKey, "NoChangingWallPaper");
            status.PolicyLockedCurrentUser = IsHiveDwordEnabled(RegistryHive.CurrentUser, PolicySubKey, "NoChangingWallPaper");
            status.LockScreenLocked = IsHiveDwordEnabled(RegistryHive.LocalMachine, PersonalizationPolicySubKey, "NoChangingLockScreen");
            status.GpoWallpaperEnforced = IsGpoWallpaperEnforced();

            return status;
        }

        internal static string FormatStatusText(InstallStatus status)
        {
            string installPart;
            if (status.InstalledAllUsers && status.InstalledCurrentUser)
            {
                installPart = "Startup Reset: Installed for All Users AND Current User.";
            }
            else if (status.InstalledAllUsers)
            {
                installPart = "Startup Reset: Installed for All Users (Machine-wide).";
            }
            else if (status.InstalledCurrentUser)
            {
                installPart = "Startup Reset: Installed for Current User only.";
            }
            else
            {
                installPart = "Startup Reset: Not installed yet.";
            }

            if (status.TaskInstalled)
            {
                installPart += " (+ Scheduled Task: logon & unlock)";
            }

            string policyPart;
            if (status.PolicyLockedAllUsers && status.PolicyLockedCurrentUser)
            {
                policyPart = "Windows Settings: Locked (All Users & Current User).";
            }
            else if (status.PolicyLockedAllUsers)
            {
                policyPart = "Windows Settings: Locked (All Users - students cannot change).";
            }
            else if (status.PolicyLockedCurrentUser)
            {
                policyPart = "Windows Settings: Locked (Current User).";
            }
            else
            {
                policyPart = "Windows Settings: Unlocked (wallpaper can be changed in Settings).";
            }

            List<string> extras = new List<string>();
            if (status.GpoWallpaperEnforced) extras.Add("Group Policy wallpaper enforced");
            if (status.LockScreenLocked) extras.Add("Lock Screen locked");
            string extraPart = extras.Count > 0 ? "\nExtra Policies: " + string.Join(" | ", extras.ToArray()) + "." : "";

            return installPart + "\n" + policyPart + extraPart;
        }

        internal static BundledConfig LoadBundledConfig()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream cfgStream = asm.GetManifestResourceStream(ResourceConfig))
                using (Stream imgStream = asm.GetManifestResourceStream(ResourceWallpaper))
                {
                    if (cfgStream == null || imgStream == null)
                    {
                        return null;
                    }

                    BundledConfig cfg = new BundledConfig();
                    cfg.Style = "Fill";
                    cfg.AllUsers = true;
                    cfg.LockWallpaper = true;
                    cfg.LockScreen = false;
                    cfg.EnforcePolicy = false;
                    cfg.UseTaskScheduler = false;
                    cfg.ImageExt = ".jpg";
                    cfg.ImageName = "wallpaper.jpg";

                    using (StreamReader reader = new StreamReader(cfgStream, Encoding.UTF8))
                    {
                        string line;
                        while ((line = reader.ReadLine()) != null)
                        {
                            line = line.Trim();
                            if (line.Length == 0 || line.StartsWith("#")) continue;
                            int eq = line.IndexOf('=');
                            if (eq <= 0) continue;
                            string key = line.Substring(0, eq).Trim();
                            string val = line.Substring(eq + 1).Trim();

                            if (key.Equals("Style", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.Style = NormalizeStyle(val);
                            }
                            else if (key.Equals("AllUsers", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.AllUsers = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (key.Equals("LockWallpaper", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.LockWallpaper = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (key.Equals("LockScreen", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.LockScreen = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (key.Equals("EnforcePolicy", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.EnforcePolicy = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (key.Equals("UseTaskScheduler", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.UseTaskScheduler = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                            }
                            else if (key.Equals("ImageExt", StringComparison.OrdinalIgnoreCase))
                            {
                                cfg.ImageExt = string.IsNullOrEmpty(val) ? ".jpg" : val;
                            }
                            else if (key.Equals("ImageName", StringComparison.OrdinalIgnoreCase))
                            {
                                if (!string.IsNullOrEmpty(val)) cfg.ImageName = val;
                            }
                        }
                    }

                    return cfg;
                }
            }
            catch
            {
                return null;
            }
        }

        internal static Image LoadBundledPreviewImage()
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream imgStream = asm.GetManifestResourceStream(ResourceWallpaper))
                {
                    if (imgStream == null) return null;
                    using (MemoryStream ms = new MemoryStream())
                    {
                        imgStream.CopyTo(ms);
                        ms.Position = 0;
                        using (Image img = Image.FromStream(ms))
                        {
                            return new Bitmap(img);
                        }
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        internal static string ExtractEmbeddedWallpaperToTemp(string ext)
        {
            if (string.IsNullOrEmpty(ext)) ext = ".jpg";
            if (!ext.StartsWith(".")) ext = "." + ext;

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream imgStream = asm.GetManifestResourceStream(ResourceWallpaper))
            {
                if (imgStream == null) return null;

                string tempPath = Path.Combine(
                    Path.Combine(Path.GetTempPath(), AppName + "_" + Guid.NewGuid().ToString("N")),
                    "bundled_wallpaper" + ext);
                Directory.CreateDirectory(Path.GetDirectoryName(tempPath));

                using (FileStream fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write))
                {
                    imgStream.CopyTo(fs);
                }

                return tempPath;
            }
        }

        internal static string ExtractEmbeddedWallpaperToPersistent(string ext)
        {
            if (string.IsNullOrEmpty(ext)) ext = ".jpg";
            if (!ext.StartsWith(".")) ext = "." + ext;

            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream imgStream = asm.GetManifestResourceStream(ResourceWallpaper))
            {
                if (imgStream == null) return null;

                Directory.CreateDirectory(UserDataDir);
                string persistentPath = Path.Combine(UserDataDir, "bundled_wallpaper" + ext.ToLowerInvariant());

                using (FileStream fs = new FileStream(persistentPath, FileMode.Create, FileAccess.Write))
                {
                    imgStream.CopyTo(fs);
                }

                return persistentPath;
            }
        }

        internal static string FindCscCompiler()
        {
            string winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
            string[] candidates = new string[]
            {
                Path.Combine(winDir, @"Microsoft.NET\Framework64\v4.0.30319\csc.exe"),
                Path.Combine(winDir, @"Microsoft.NET\Framework\v4.0.30319\csc.exe")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    return candidates[i];
                }
            }

            return null;
        }

        internal static void BuildSingleFileInstaller(
            string outputExePath,
            string imagePath,
            string style,
            bool allUsers,
            bool lockWallpaper,
            bool lockScreen,
            bool enforcePolicy,
            bool useTaskScheduler)
        {
            if (string.IsNullOrEmpty(outputExePath))
            {
                throw new ArgumentException("Output file path is required.");
            }
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                throw new FileNotFoundException("Wallpaper image not found.", imagePath);
            }

            string cscPath = FindCscCompiler();
            if (string.IsNullOrEmpty(cscPath))
            {
                throw new InvalidOperationException(".NET Framework 4.x compiler (csc.exe) was not found on this PC.");
            }

            string workDir = Path.Combine(Path.GetTempPath(), AppName + "_Build_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workDir);

            try
            {
                string sourceFile = Path.Combine(workDir, "Program.cs");
                ExtractSourceCodeTo(sourceFile);

                string manifestFile = Path.Combine(workDir, "app.manifest");
                bool hasManifest = TryExtractOptionalAsset(ResourceManifest, "app.manifest", manifestFile);

                string iconFile = Path.Combine(workDir, "app.ico");
                bool hasIcon = TryExtractOptionalAsset(ResourceIcon, "app.ico", iconFile);

                string wallpaperResFile = Path.Combine(workDir, "embedded_wallpaper");
                File.Copy(imagePath, wallpaperResFile, true);

                string ext = Path.GetExtension(imagePath);
                if (string.IsNullOrEmpty(ext)) ext = ".jpg";
                string imageName = Path.GetFileName(imagePath);

                StringBuilder cfgBuilder = new StringBuilder();
                cfgBuilder.AppendLine("Style=" + NormalizeStyle(style));
                cfgBuilder.AppendLine("AllUsers=" + (allUsers ? "true" : "false"));
                cfgBuilder.AppendLine("LockWallpaper=" + (lockWallpaper ? "true" : "false"));
                cfgBuilder.AppendLine("LockScreen=" + (lockScreen ? "true" : "false"));
                cfgBuilder.AppendLine("EnforcePolicy=" + (enforcePolicy ? "true" : "false"));
                cfgBuilder.AppendLine("UseTaskScheduler=" + (useTaskScheduler ? "true" : "false"));
                cfgBuilder.AppendLine("ImageExt=" + ext);
                cfgBuilder.AppendLine("ImageName=" + imageName);

                string configResFile = Path.Combine(workDir, "embedded_config.ini");
                File.WriteAllText(configResFile, cfgBuilder.ToString(), Encoding.UTF8);

                string tempOutExe = Path.Combine(workDir, "SetupOutput.exe");
                StringBuilder argsBuilder = new StringBuilder();
                argsBuilder.Append("/nologo /target:winexe /platform:anycpu /optimize+ ");
                argsBuilder.AppendFormat("/out:\"{0}\" ", tempOutExe);
                if (hasManifest) argsBuilder.AppendFormat("/win32manifest:\"{0}\" ", manifestFile);
                if (hasIcon) argsBuilder.AppendFormat("/win32icon:\"{0}\" ", iconFile);
                argsBuilder.Append("/reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll ");
                // Intentionally omit ResourceSource from the generated setup wizard to reduce size and AV heuristics.
                argsBuilder.AppendFormat("/resource:\"{0}\",{1} ", wallpaperResFile, ResourceWallpaper);
                argsBuilder.AppendFormat("/resource:\"{0}\",{1} ", configResFile, ResourceConfig);
                argsBuilder.AppendFormat("\"{0}\"", sourceFile);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = cscPath;
                psi.Arguments = argsBuilder.ToString();
                psi.UseShellExecute = false;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.CreateNoWindow = true;

                using (Process p = Process.Start(psi))
                {
                    string stdout = p.StandardOutput.ReadToEnd();
                    string stderr = p.StandardError.ReadToEnd();
                    p.WaitForExit();

                    if (p.ExitCode != 0 || !File.Exists(tempOutExe))
                    {
                        string details = (stdout + "\n" + stderr).Trim();
                        throw new InvalidOperationException("Compiler failed:\n" + details);
                    }
                }

                string outDir = Path.GetDirectoryName(Path.GetFullPath(outputExePath));
                if (!string.IsNullOrEmpty(outDir))
                {
                    Directory.CreateDirectory(outDir);
                }
                File.Copy(tempOutExe, outputExePath, true);
            }
            finally
            {
                SafeDeleteDirectory(workDir, null, null);
            }
        }

        private static bool TryExtractOptionalAsset(string resourceName, string fileName, string destPath)
        {
            try
            {
                Assembly asm = Assembly.GetExecutingAssembly();
                using (Stream s = asm.GetManifestResourceStream(resourceName))
                {
                    if (s != null)
                    {
                        using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                        {
                            s.CopyTo(fs);
                        }
                        return true;
                    }
                }

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] diskCandidates = new string[]
                {
                    Path.Combine(baseDir, Path.Combine(@"..\src", fileName)),
                    Path.Combine(baseDir, Path.Combine("src", fileName)),
                    Path.Combine(baseDir, fileName)
                };

                for (int i = 0; i < diskCandidates.Length; i++)
                {
                    if (File.Exists(diskCandidates[i]))
                    {
                        File.Copy(diskCandidates[i], destPath, true);
                        return true;
                    }
                }
            }
            catch
            {
            }
            return false;
        }

        private static void ExtractSourceCodeTo(string destPath)
        {
            Assembly asm = Assembly.GetExecutingAssembly();
            using (Stream srcStream = asm.GetManifestResourceStream(ResourceSource))
            {
                if (srcStream != null)
                {
                    using (FileStream fs = new FileStream(destPath, FileMode.Create, FileAccess.Write))
                    {
                        srcStream.CopyTo(fs);
                    }
                    return;
                }
            }

            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string[] diskCandidates = new string[]
            {
                Path.Combine(baseDir, @"..\src\Program.cs"),
                Path.Combine(baseDir, @"src\Program.cs"),
                Path.Combine(baseDir, "Program.cs")
            };

            for (int i = 0; i < diskCandidates.Length; i++)
            {
                if (File.Exists(diskCandidates[i]))
                {
                    File.Copy(diskCandidates[i], destPath, true);
                    return;
                }
            }

            throw new InvalidOperationException(
                "Embedded source code resource was not found. Rebuild the app using build.bat first.");
        }

        internal static void SafeDeleteFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                if (File.Exists(path)) File.Delete(path);
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent) &&
                    Path.GetFileName(parent).StartsWith(AppName + "_", StringComparison.OrdinalIgnoreCase))
                {
                    SafeDeleteDirectory(parent, null, null);
                }
            }
            catch
            {
            }
        }

        private static void SafeDeleteDirectory(string path, string currentExe, List<string> deferredDirs)
        {
            try
            {
                if (!Directory.Exists(path)) return;

                if (!string.IsNullOrEmpty(currentExe))
                {
                    string fullDir = Path.GetFullPath(path).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                    string fullExe = Path.GetFullPath(currentExe);
                    if (fullExe.StartsWith(fullDir, StringComparison.OrdinalIgnoreCase))
                    {
                        // Running from inside this folder: delete other files now and queue folder removal after exit.
                        foreach (string file in Directory.GetFiles(path))
                        {
                            if (!string.Equals(Path.GetFullPath(file), fullExe, StringComparison.OrdinalIgnoreCase))
                            {
                                try { File.Delete(file); } catch { }
                            }
                        }
                        if (deferredDirs != null)
                        {
                            deferredDirs.Add(path);
                        }
                        return;
                    }
                }

                Directory.Delete(path, true);
            }
            catch
            {
            }
        }

        internal static WallpaperConfig LoadActiveConfig()
        {
            string[] candidates = new string[]
            {
                Path.Combine(MachineDataDir, "config.ini"),
                Path.Combine(UserDataDir, "config.ini"),
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.ini")
            };

            for (int i = 0; i < candidates.Length; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    return LoadConfig(candidates[i]);
                }
            }

            return null;
        }

        private static void SaveConfig(string path, WallpaperConfig cfg)
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine("ImagePath=" + (cfg.ImagePath ?? ""));
            sb.AppendLine("Style=" + (cfg.Style ?? "Fill"));
            sb.AppendLine("LockWallpaper=" + (cfg.LockWallpaper ? "true" : "false"));
            sb.AppendLine("LockScreen=" + (cfg.LockScreen ? "true" : "false"));
            sb.AppendLine("EnforcePolicy=" + (cfg.EnforcePolicy ? "true" : "false"));
            sb.AppendLine("UseTaskScheduler=" + (cfg.UseTaskScheduler ? "true" : "false"));
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private static WallpaperConfig LoadConfig(string path)
        {
            WallpaperConfig cfg = new WallpaperConfig();
            cfg.Style = "Fill";
            string[] lines = File.ReadAllLines(path, Encoding.UTF8);
            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i].Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string key = line.Substring(0, eq).Trim();
                string val = line.Substring(eq + 1).Trim();
                if (key.Equals("ImagePath", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.ImagePath = val;
                }
                else if (key.Equals("Style", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.Style = NormalizeStyle(val);
                }
                else if (key.Equals("LockWallpaper", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.LockWallpaper = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                else if (key.Equals("LockScreen", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.LockScreen = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                else if (key.Equals("EnforcePolicy", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.EnforcePolicy = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
                else if (key.Equals("UseTaskScheduler", StringComparison.OrdinalIgnoreCase))
                {
                    cfg.UseTaskScheduler = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                }
            }
            return cfg;
        }

        internal static bool IsRunningFromInstallDir()
        {
            try
            {
                string currentExe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName);
                string mDir = Path.GetFullPath(MachineProgramDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                string uDir = Path.GetFullPath(UserDataDir).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                return currentExe.StartsWith(mDir, StringComparison.OrdinalIgnoreCase) ||
                       currentExe.StartsWith(uDir, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        internal static Icon LoadAppIcon()
        {
            try
            {
                return Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName);
            }
            catch
            {
                return null;
            }
        }

        internal static bool RunElevatedSelf(string arguments)
        {
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = Process.GetCurrentProcess().MainModule.FileName;
                psi.Arguments = arguments;
                psi.Verb = "runas";
                psi.UseShellExecute = true;

                using (Process p = Process.Start(psi))
                {
                    if (p != null)
                    {
                        p.WaitForExit();
                        return p.ExitCode == 0;
                    }
                }
                return false;
            }
            catch (System.ComponentModel.Win32Exception)
            {
                // User cancelled UAC prompt.
                return false;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Elevation failed: " + ex.Message,
                    AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }
    }

    internal static class UiActions
    {
        internal static bool UninstallWithElevation(out bool shouldCloseApp)
        {
            shouldCloseApp = false;
            InstallStatus status = Program.GetInstallStatus();
            if (!status.InstalledAllUsers && !status.InstalledCurrentUser && !status.TaskInstalled &&
                !status.PolicyLockedAllUsers && !status.PolicyLockedCurrentUser &&
                !status.GpoWallpaperEnforced && !status.LockScreenLocked)
            {
                MessageBox.Show("Classroom Wallpaper Reset is not currently installed on this PC.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            bool needsAdmin = status.InstalledAllUsers || status.TaskInstalled ||
                              status.PolicyLockedAllUsers || status.GpoWallpaperEnforced || status.LockScreenLocked;

            if (needsAdmin && !Program.IsAdministrator())
            {
                if (Program.RunElevatedSelf("--uninstall --silent-success"))
                {
                    bool unused;
                    try { Program.Uninstall(false, true, false, out unused); } catch { }
                    shouldCloseApp = Program.IsRunningFromInstallDir();
                    MessageBox.Show(
                        shouldCloseApp
                            ? "Uninstalled successfully. The app will close now to finish removing its folder."
                            : "Uninstalled successfully.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                }
                return false;
            }

            try
            {
                bool selfDeleteScheduled;
                Program.Uninstall(true, true, true, out selfDeleteScheduled);
                shouldCloseApp = selfDeleteScheduled;
                MessageBox.Show(
                    selfDeleteScheduled
                        ? "Uninstalled successfully. The app will close now to finish removing its folder."
                        : "Uninstalled successfully.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Uninstall failed: " + ex.Message,
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        internal static bool LockSettingsWithElevation(bool defaultAllUsers, bool lockScreen, bool enforcePolicy)
        {
            InstallStatus status = Program.GetInstallStatus();
            bool allUsers = status.InstalledAllUsers || (!status.InstalledCurrentUser && defaultAllUsers);

            if (allUsers && !Program.IsAdministrator())
            {
                string args = "--lock-policy --all-users --silent-success" +
                    (lockScreen ? " --lock-screen" : " --no-lock-screen") +
                    (enforcePolicy ? " --enforce-policy" : " --no-enforce-policy");

                if (Program.RunElevatedSelf(args))
                {
                    MessageBox.Show("Windows Settings locked! If Settings is currently open, close and reopen it to see the lock.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                }
                return false;
            }

            try
            {
                Program.LockPolicy(allUsers, allUsers && lockScreen, allUsers && enforcePolicy);
                MessageBox.Show("Windows Settings locked! If Settings is currently open, close and reopen it to see the lock.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to lock settings: " + ex.Message,
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return false;
            }
        }

        internal static bool UnlockSettingsWithElevation(string followUpTip)
        {
            try { Program.UnlockCurrentUserPolicy(); } catch { }

            InstallStatus status = Program.GetInstallStatus();
            bool needsAdmin = status.PolicyLockedAllUsers || status.GpoWallpaperEnforced || status.LockScreenLocked;

            if (needsAdmin && !Program.IsAdministrator())
            {
                if (!Program.RunElevatedSelf("--unlock-policy --silent-success"))
                {
                    MessageBox.Show("Administrator approval is required to unlock the All-Users policy.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return false;
                }
            }
            else
            {
                try
                {
                    Program.UnlockPolicy();
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to unlock settings: " + ex.Message,
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return false;
                }
            }

            MessageBox.Show(
                "Windows Settings unlocked! Reopen Settings if it was already open, then set any temporary wallpaper (e.g., for inspection).\n\n" +
                followUpTip,
                Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return true;
        }
    }

    internal sealed class WallpaperConfig
    {
        public string ImagePath { get; set; }
        public string Style { get; set; }
        public bool LockWallpaper { get; set; }
        public bool LockScreen { get; set; }
        public bool EnforcePolicy { get; set; }
        public bool UseTaskScheduler { get; set; }
    }

    internal sealed class BundledConfig
    {
        public string Style { get; set; }
        public bool AllUsers { get; set; }
        public bool LockWallpaper { get; set; }
        public bool LockScreen { get; set; }
        public bool EnforcePolicy { get; set; }
        public bool UseTaskScheduler { get; set; }
        public string ImageExt { get; set; }
        public string ImageName { get; set; }
    }

    internal sealed class InstallStatus
    {
        public bool InstalledAllUsers { get; set; }
        public bool InstalledCurrentUser { get; set; }
        public bool TaskInstalled { get; set; }
        public bool PolicyLockedAllUsers { get; set; }
        public bool PolicyLockedCurrentUser { get; set; }
        public bool LockScreenLocked { get; set; }
        public bool GpoWallpaperEnforced { get; set; }
    }

    internal sealed class MainForm : Form
    {
        private TextBox txtImagePath;
        private ComboBox cmbStyle;
        private RadioButton rbAllUsers;
        private RadioButton rbCurrentUser;
        private CheckBox chkLockWallpaper;
        private CheckBox chkEnforceGpo;
        private CheckBox chkLockScreen;
        private CheckBox chkTaskScheduler;
        private PictureBox picPreview;
        private Label lblStatus;
        private Button btnInstall;
        private Button btnUninstall;
        private Button btnApplyNow;
        private Button btnLockSettings;
        private Button btnUnlockSettings;
        private Button btnOpenSettings;
        private Button btnBuildInstaller;

        public MainForm()
        {
            InitializeUi();
            LoadInitialState();
            UpdateScopeOptions();
        }

        private void InitializeUi()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Text = Program.AppTitle + " v" + Program.AppVersion;
            Icon = Program.LoadAppIcon();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5F);
            ClientSize = new Size(600, 622);

            Label lblHeader = new Label();
            lblHeader.Text = "Configure startup wallpaper reset for this PC, or build a single-file .exe for all classroom PCs.";
            lblHeader.Location = new Point(16, 12);
            lblHeader.Size = new Size(568, 22);
            Controls.Add(lblHeader);

            Label lblImage = new Label();
            lblImage.Text = "Default Wallpaper Image:";
            lblImage.Location = new Point(16, 40);
            lblImage.Size = new Size(220, 20);
            Controls.Add(lblImage);

            txtImagePath = new TextBox();
            txtImagePath.Location = new Point(16, 62);
            txtImagePath.Size = new Size(380, 25);
            txtImagePath.TextChanged += delegate { UpdatePreview(); };
            Controls.Add(txtImagePath);

            Button btnBrowse = new Button();
            btnBrowse.Text = "Browse...";
            btnBrowse.Location = new Point(404, 61);
            btnBrowse.Size = new Size(82, 27);
            btnBrowse.Click += OnBrowseClick;
            Controls.Add(btnBrowse);

            Button btnWinDefault = new Button();
            btnWinDefault.Text = "Win Default";
            btnWinDefault.Location = new Point(492, 61);
            btnWinDefault.Size = new Size(92, 27);
            btnWinDefault.Click += delegate
            {
                string def = Program.FindWindowsDefaultWallpaper();
                if (!string.IsNullOrEmpty(def))
                {
                    txtImagePath.Text = def;
                }
                else
                {
                    MessageBox.Show("Could not find the built-in Windows wallpaper image.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            };
            Controls.Add(btnWinDefault);

            picPreview = new PictureBox();
            picPreview.Location = new Point(16, 98);
            picPreview.Size = new Size(286, 166);
            picPreview.BorderStyle = BorderStyle.FixedSingle;
            picPreview.SizeMode = PictureBoxSizeMode.Zoom;
            picPreview.BackColor = Color.FromArgb(32, 32, 32);
            Controls.Add(picPreview);

            Label lblStyle = new Label();
            lblStyle.Text = "Display Fit:";
            lblStyle.Location = new Point(318, 98);
            lblStyle.Size = new Size(120, 20);
            Controls.Add(lblStyle);

            cmbStyle = new ComboBox();
            cmbStyle.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbStyle.Location = new Point(318, 120);
            cmbStyle.Size = new Size(266, 25);
            cmbStyle.Items.AddRange(new object[] { "Fill", "Fit", "Stretch", "Tile", "Center", "Span" });
            cmbStyle.SelectedIndex = 0;
            Controls.Add(cmbStyle);

            GroupBox grpScope = new GroupBox();
            grpScope.Text = "Install Scope";
            grpScope.Location = new Point(318, 156);
            grpScope.Size = new Size(266, 108);
            Controls.Add(grpScope);

            rbAllUsers = new RadioButton();
            rbAllUsers.Text = "All Users (Admin - Recommended)";
            rbAllUsers.Location = new Point(10, 24);
            rbAllUsers.Size = new Size(246, 22);
            rbAllUsers.Checked = true;
            rbAllUsers.CheckedChanged += delegate { UpdateScopeOptions(); };
            grpScope.Controls.Add(rbAllUsers);

            rbCurrentUser = new RadioButton();
            rbCurrentUser.Text = "Current User only (No Admin)";
            rbCurrentUser.Location = new Point(10, 50);
            rbCurrentUser.Size = new Size(246, 22);
            rbCurrentUser.CheckedChanged += delegate { UpdateScopeOptions(); };
            grpScope.Controls.Add(rbCurrentUser);

            Label lblAdminNote = new Label();
            lblAdminNote.Text = Program.IsAdministrator()
                ? "Running as Administrator."
                : "Will prompt for Admin if All Users is picked.";
            lblAdminNote.ForeColor = SystemColors.GrayText;
            lblAdminNote.Font = new Font("Segoe UI", 8F);
            lblAdminNote.Location = new Point(10, 78);
            lblAdminNote.Size = new Size(246, 20);
            grpScope.Controls.Add(lblAdminNote);

            GroupBox grpProtection = new GroupBox();
            grpProtection.Text = "Protection & Trigger Options";
            grpProtection.Location = new Point(16, 276);
            grpProtection.Size = new Size(568, 82);
            Controls.Add(grpProtection);

            chkLockWallpaper = new CheckBox();
            chkLockWallpaper.Text = "Lock Windows Settings on install";
            chkLockWallpaper.Location = new Point(12, 22);
            chkLockWallpaper.Size = new Size(268, 22);
            chkLockWallpaper.Checked = true;
            grpProtection.Controls.Add(chkLockWallpaper);

            chkEnforceGpo = new CheckBox();
            chkEnforceGpo.Text = "Enforce via Group Policy (All Users)";
            chkEnforceGpo.Location = new Point(288, 22);
            chkEnforceGpo.Size = new Size(270, 22);
            chkEnforceGpo.Checked = false;
            grpProtection.Controls.Add(chkEnforceGpo);

            chkLockScreen = new CheckBox();
            chkLockScreen.Text = "Also lock Lock Screen (All Users)";
            chkLockScreen.Location = new Point(12, 48);
            chkLockScreen.Size = new Size(268, 22);
            chkLockScreen.Checked = false;
            grpProtection.Controls.Add(chkLockScreen);

            chkTaskScheduler = new CheckBox();
            chkTaskScheduler.Text = "Task Scheduler: reset on logon & unlock";
            chkTaskScheduler.Location = new Point(288, 48);
            chkTaskScheduler.Size = new Size(270, 22);
            chkTaskScheduler.Checked = false;
            grpProtection.Controls.Add(chkTaskScheduler);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 368);
            lblStatus.Size = new Size(568, 64);
            lblStatus.BorderStyle = BorderStyle.Fixed3D;
            lblStatus.Padding = new Padding(6, 5, 6, 5);
            Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install Startup Reset";
            btnInstall.Location = new Point(16, 444);
            btnInstall.Size = new Size(228, 36);
            btnInstall.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnInstall.Click += OnInstallClick;
            Controls.Add(btnInstall);

            btnApplyNow = new Button();
            btnApplyNow.Text = "Test Now";
            btnApplyNow.Location = new Point(252, 444);
            btnApplyNow.Size = new Size(162, 36);
            btnApplyNow.Click += OnApplyNowClick;
            Controls.Add(btnApplyNow);

            btnUninstall = new Button();
            btnUninstall.Text = "Uninstall";
            btnUninstall.Location = new Point(422, 444);
            btnUninstall.Size = new Size(162, 36);
            btnUninstall.Click += OnUninstallClick;
            Controls.Add(btnUninstall);

            btnLockSettings = new Button();
            btnLockSettings.Text = "Lock Settings";
            btnLockSettings.Location = new Point(16, 488);
            btnLockSettings.Size = new Size(182, 34);
            btnLockSettings.Click += OnLockSettingsClick;
            Controls.Add(btnLockSettings);

            btnUnlockSettings = new Button();
            btnUnlockSettings.Text = "Unlock Settings";
            btnUnlockSettings.Location = new Point(206, 488);
            btnUnlockSettings.Size = new Size(182, 34);
            btnUnlockSettings.Click += OnUnlockSettingsClick;
            Controls.Add(btnUnlockSettings);

            btnOpenSettings = new Button();
            btnOpenSettings.Text = "Open Background Settings";
            btnOpenSettings.Location = new Point(396, 488);
            btnOpenSettings.Size = new Size(188, 34);
            btnOpenSettings.Click += delegate { Program.OpenBackgroundSettings(); };
            Controls.Add(btnOpenSettings);

            btnBuildInstaller = new Button();
            btnBuildInstaller.Text = "Build Single-File Installer (.exe)...";
            btnBuildInstaller.Location = new Point(16, 530);
            btnBuildInstaller.Size = new Size(568, 38);
            btnBuildInstaller.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnBuildInstaller.Click += OnBuildInstallerClick;
            Controls.Add(btnBuildInstaller);

            Label lblHint = new Label();
            lblHint.Text = "Inspection tip: Click 'Unlock Settings' then 'Open Background Settings' to set a temporary wallpaper.\n" +
                           "Deployment tip: Build a single-file .exe to copy to multiple classroom PCs (or use deploy_classroom.bat).";
            lblHint.ForeColor = SystemColors.GrayText;
            lblHint.Font = new Font("Segoe UI", 8.25F);
            lblHint.Location = new Point(16, 576);
            lblHint.Size = new Size(568, 38);
            Controls.Add(lblHint);

            ResumeLayout(false);
        }

        private void UpdateScopeOptions()
        {
            bool allUsers = rbAllUsers.Checked;
            chkEnforceGpo.Enabled = allUsers;
            chkLockScreen.Enabled = allUsers;
            chkTaskScheduler.Enabled = allUsers;
            if (!allUsers)
            {
                chkEnforceGpo.Checked = false;
                chkLockScreen.Checked = false;
                chkTaskScheduler.Checked = false;
            }
        }

        private void LoadInitialState()
        {
            WallpaperConfig cfg = Program.LoadActiveConfig();
            if (cfg != null && !string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
            {
                txtImagePath.Text = cfg.ImagePath;
                int idx = cmbStyle.Items.IndexOf(cfg.Style ?? "Fill");
                cmbStyle.SelectedIndex = idx >= 0 ? idx : 0;
                chkLockWallpaper.Checked = cfg.LockWallpaper;
                chkLockScreen.Checked = cfg.LockScreen;
                chkEnforceGpo.Checked = cfg.EnforcePolicy;
                chkTaskScheduler.Checked = cfg.UseTaskScheduler;
            }
            else
            {
                txtImagePath.Text = Program.FindWindowsDefaultWallpaper();
            }

            UpdatePreview();
            RefreshStatus();
        }

        private void RefreshStatus()
        {
            InstallStatus status = Program.GetInstallStatus();
            lblStatus.Text = Program.FormatStatusText(status);
            lblStatus.ForeColor = (status.InstalledAllUsers || status.InstalledCurrentUser || status.TaskInstalled)
                ? Color.DarkGreen
                : Color.DarkSlateGray;
        }

        private void UpdatePreview()
        {
            string path = txtImagePath.Text.Trim();
            if (picPreview.Image != null)
            {
                Image old = picPreview.Image;
                picPreview.Image = null;
                old.Dispose();
            }

            if (!string.IsNullOrEmpty(path) && File.Exists(path))
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                    using (Image img = Image.FromStream(fs))
                    {
                        picPreview.Image = new Bitmap(img);
                    }
                }
                catch
                {
                    picPreview.Image = null;
                }
            }
        }

        private void OnBrowseClick(object sender, EventArgs e)
        {
            using (OpenFileDialog dlg = new OpenFileDialog())
            {
                dlg.Title = "Select Default Classroom Wallpaper";
                dlg.Filter = "Image Files (*.jpg;*.jpeg;*.png;*.bmp)|*.jpg;*.jpeg;*.png;*.bmp|All Files (*.*)|*.*";
                if (dlg.ShowDialog(this) == DialogResult.OK)
                {
                    txtImagePath.Text = dlg.FileName;
                }
            }
        }

        private void OnApplyNowClick(object sender, EventArgs e)
        {
            string path = txtImagePath.Text.Trim();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                MessageBox.Show("Please select a valid wallpaper image file first.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                Program.ApplyWallpaper(path, cmbStyle.SelectedItem.ToString());
                MessageBox.Show("Wallpaper applied! Check your desktop.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Failed to apply wallpaper: " + ex.Message,
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            string path = txtImagePath.Text.Trim();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                MessageBox.Show("Please select a valid wallpaper image file first.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            bool allUsers = rbAllUsers.Checked;
            string style = cmbStyle.SelectedItem.ToString();
            bool lockIt = chkLockWallpaper.Checked;
            bool lockScreen = allUsers && chkLockScreen.Checked;
            bool enforcePolicy = allUsers && chkEnforceGpo.Checked;
            bool useTask = allUsers && chkTaskScheduler.Checked;

            if (allUsers && !Program.IsAdministrator())
            {
                string args = string.Format(
                    "--install --all-users --silent-success --image \"{0}\" --style {1} {2} {3} {4} {5}",
                    path,
                    style,
                    lockIt ? "--lock" : "--unlock",
                    lockScreen ? "--lock-screen" : "--no-lock-screen",
                    enforcePolicy ? "--enforce-policy" : "--no-enforce-policy",
                    useTask ? "--task-scheduler" : "--no-task-scheduler");

                if (Program.RunElevatedSelf(args))
                {
                    try { Program.ApplyWallpaper(path, style); } catch { }
                    RefreshStatus();
                    MessageBox.Show("Installed for All Users! The wallpaper will now reset automatically on every startup/logon.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            try
            {
                Program.Install(path, style, allUsers, lockIt, lockScreen, enforcePolicy, useTask);
                RefreshStatus();
                MessageBox.Show("Installed successfully! The wallpaper will now reset automatically on startup/logon.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Install failed: " + ex.Message,
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            bool shouldClose;
            if (UiActions.UninstallWithElevation(out shouldClose))
            {
                if (shouldClose)
                {
                    Close();
                    return;
                }
                RefreshStatus();
            }
        }

        private void OnLockSettingsClick(object sender, EventArgs e)
        {
            if (UiActions.LockSettingsWithElevation(rbAllUsers.Checked, chkLockScreen.Checked, chkEnforceGpo.Checked))
            {
                chkLockWallpaper.Checked = true;
                RefreshStatus();
            }
        }

        private void OnUnlockSettingsClick(object sender, EventArgs e)
        {
            bool unlocked = UiActions.UnlockSettingsWithElevation("Click 'Lock Settings' and 'Test Now' when finished.");
            RefreshStatus();
            if (unlocked)
            {
                chkLockWallpaper.Checked = false;
            }
        }

        private void OnBuildInstallerClick(object sender, EventArgs e)
        {
            string path = txtImagePath.Text.Trim();
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                MessageBox.Show("Please select a valid wallpaper image file first.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            using (SaveFileDialog dlg = new SaveFileDialog())
            {
                dlg.Title = "Save Single-File Classroom Installer";
                dlg.Filter = "Application (*.exe)|*.exe";
                dlg.FileName = "ClassroomWallpaperSetup.exe";
                if (dlg.ShowDialog(this) != DialogResult.OK)
                {
                    return;
                }

                bool allUsers = rbAllUsers.Checked;
                string style = cmbStyle.SelectedItem.ToString();
                bool lockIt = chkLockWallpaper.Checked;
                bool lockScreen = allUsers && chkLockScreen.Checked;
                bool enforcePolicy = allUsers && chkEnforceGpo.Checked;
                bool useTask = allUsers && chkTaskScheduler.Checked;

                Cursor = Cursors.WaitCursor;
                btnBuildInstaller.Enabled = false;
                try
                {
                    Program.BuildSingleFileInstaller(dlg.FileName, path, style, allUsers, lockIt, lockScreen, enforcePolicy, useTask);
                    MessageBox.Show(
                        "Single-file installer created successfully!\n\n" +
                        "File: " + dlg.FileName + "\n\n" +
                        "Copy this single .exe file to your classroom PCs and run it on each PC to install.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show("Failed to build single-file installer:\n" + ex.Message,
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
                finally
                {
                    btnBuildInstaller.Enabled = true;
                    Cursor = Cursors.Default;
                }
            }
        }
    }

    internal sealed class SetupWizardForm : Form
    {
        private readonly BundledConfig bundle;
        private PictureBox picPreview;
        private CheckBox chkLockOnInstall;
        private Label lblStatus;
        private Button btnInstall;
        private Button btnApplyNow;
        private Button btnUninstall;
        private Button btnLockSettings;
        private Button btnUnlockSettings;
        private Button btnOpenSettings;

        public SetupWizardForm(BundledConfig bundle)
        {
            this.bundle = bundle;
            InitializeUi();
            LoadPreview();
            RefreshStatus();
        }

        private void InitializeUi()
        {
            SuspendLayout();
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            Text = Program.AppTitle + " - Setup Wizard v" + Program.AppVersion;
            Icon = Program.LoadAppIcon();
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5F);
            ClientSize = new Size(576, 448);

            Label lblHeader = new Label();
            lblHeader.Text = "Classroom Wallpaper Setup Wizard - Single-file installer ready for this PC.";
            lblHeader.Location = new Point(16, 12);
            lblHeader.Size = new Size(544, 22);
            Controls.Add(lblHeader);

            picPreview = new PictureBox();
            picPreview.Location = new Point(16, 42);
            picPreview.Size = new Size(274, 174);
            picPreview.BorderStyle = BorderStyle.FixedSingle;
            picPreview.SizeMode = PictureBoxSizeMode.Zoom;
            picPreview.BackColor = Color.FromArgb(32, 32, 32);
            Controls.Add(picPreview);

            GroupBox grpBundled = new GroupBox();
            grpBundled.Text = "Bundled Configuration";
            grpBundled.Location = new Point(306, 42);
            grpBundled.Size = new Size(254, 174);
            Controls.Add(grpBundled);

            Label lblImageName = new Label();
            lblImageName.Text = "Image: " + (bundle.ImageName ?? "Bundled wallpaper");
            lblImageName.AutoEllipsis = true;
            lblImageName.Location = new Point(12, 24);
            lblImageName.Size = new Size(230, 20);
            grpBundled.Controls.Add(lblImageName);

            Label lblStyle = new Label();
            lblStyle.Text = "Display Fit: " + bundle.Style;
            lblStyle.Location = new Point(12, 48);
            lblStyle.Size = new Size(230, 20);
            grpBundled.Controls.Add(lblStyle);

            Label lblScope = new Label();
            lblScope.Text = "Scope: " + (bundle.AllUsers ? "All Users (Admin)" : "Current User only");
            lblScope.Location = new Point(12, 72);
            lblScope.Size = new Size(230, 20);
            grpBundled.Controls.Add(lblScope);

            List<string> extras = new List<string>();
            if (bundle.EnforcePolicy) extras.Add("GPO");
            if (bundle.LockScreen) extras.Add("Lock Screen");
            if (bundle.UseTaskScheduler) extras.Add("Task Scheduler");

            Label lblExtras = new Label();
            lblExtras.Text = "Extras: " + (extras.Count > 0 ? string.Join(", ", extras.ToArray()) : "Standard Run key");
            lblExtras.AutoEllipsis = true;
            lblExtras.ForeColor = SystemColors.GrayText;
            lblExtras.Font = new Font("Segoe UI", 8.25F);
            lblExtras.Location = new Point(12, 96);
            lblExtras.Size = new Size(230, 20);
            grpBundled.Controls.Add(lblExtras);

            chkLockOnInstall = new CheckBox();
            chkLockOnInstall.Text = "Lock Windows Settings on install\n(prevent student changes)";
            chkLockOnInstall.Location = new Point(12, 122);
            chkLockOnInstall.Size = new Size(230, 42);
            chkLockOnInstall.Checked = bundle.LockWallpaper;
            grpBundled.Controls.Add(chkLockOnInstall);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 228);
            lblStatus.Size = new Size(544, 62);
            lblStatus.BorderStyle = BorderStyle.Fixed3D;
            lblStatus.Padding = new Padding(6, 5, 6, 5);
            Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install";
            btnInstall.Location = new Point(16, 302);
            btnInstall.Size = new Size(210, 38);
            btnInstall.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnInstall.Click += OnInstallClick;
            Controls.Add(btnInstall);

            btnApplyNow = new Button();
            btnApplyNow.Text = "Apply Wallpaper Now";
            btnApplyNow.Location = new Point(234, 302);
            btnApplyNow.Size = new Size(166, 38);
            btnApplyNow.Click += OnApplyNowClick;
            Controls.Add(btnApplyNow);

            btnUninstall = new Button();
            btnUninstall.Text = "Uninstall";
            btnUninstall.Location = new Point(408, 302);
            btnUninstall.Size = new Size(152, 38);
            btnUninstall.Click += OnUninstallClick;
            Controls.Add(btnUninstall);

            btnLockSettings = new Button();
            btnLockSettings.Text = "Lock Settings";
            btnLockSettings.Location = new Point(16, 348);
            btnLockSettings.Size = new Size(180, 36);
            btnLockSettings.Click += OnLockSettingsClick;
            Controls.Add(btnLockSettings);

            btnUnlockSettings = new Button();
            btnUnlockSettings.Text = "Unlock (Inspection)";
            btnUnlockSettings.Location = new Point(204, 348);
            btnUnlockSettings.Size = new Size(180, 36);
            btnUnlockSettings.Click += OnUnlockSettingsClick;
            Controls.Add(btnUnlockSettings);

            btnOpenSettings = new Button();
            btnOpenSettings.Text = "Background Settings";
            btnOpenSettings.Location = new Point(392, 348);
            btnOpenSettings.Size = new Size(168, 36);
            btnOpenSettings.Click += delegate { Program.OpenBackgroundSettings(); };
            Controls.Add(btnOpenSettings);

            Label lblHint = new Label();
            lblHint.Text = "Inspection tip: Click 'Unlock (Inspection)' then 'Background Settings' to set a temporary wallpaper.\n" +
                           "Click 'Lock Settings' and 'Apply Wallpaper Now' (or restart) when inspection is over.";
            lblHint.ForeColor = SystemColors.GrayText;
            lblHint.Font = new Font("Segoe UI", 8.25F);
            lblHint.Location = new Point(16, 396);
            lblHint.Size = new Size(544, 40);
            Controls.Add(lblHint);

            ResumeLayout(false);
        }

        private void LoadPreview()
        {
            picPreview.Image = Program.LoadBundledPreviewImage();
        }

        private void RefreshStatus()
        {
            InstallStatus status = Program.GetInstallStatus();
            lblStatus.Text = Program.FormatStatusText(status);
            lblStatus.ForeColor = (status.InstalledAllUsers || status.InstalledCurrentUser || status.TaskInstalled)
                ? Color.DarkGreen
                : Color.DarkSlateGray;
        }

        private void OnInstallClick(object sender, EventArgs e)
        {
            bool allUsers = bundle.AllUsers;
            bool lockIt = chkLockOnInstall.Checked;

            if (allUsers && !Program.IsAdministrator())
            {
                string args = string.Format(
                    "--install --all-users --silent-success --style {0} {1} {2} {3} {4}",
                    bundle.Style,
                    lockIt ? "--lock" : "--unlock",
                    bundle.LockScreen ? "--lock-screen" : "--no-lock-screen",
                    bundle.EnforcePolicy ? "--enforce-policy" : "--no-enforce-policy",
                    bundle.UseTaskScheduler ? "--task-scheduler" : "--no-task-scheduler");

                if (Program.RunElevatedSelf(args))
                {
                    ApplyBundledWallpaper(false);
                    RefreshStatus();
                    MessageBox.Show("Installed for All Users! Default wallpaper will reset automatically on every startup/logon.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            string tempImg = null;
            try
            {
                tempImg = Program.ExtractEmbeddedWallpaperToTemp(bundle.ImageExt);
                Program.Install(tempImg, bundle.Style, allUsers, lockIt, bundle.LockScreen, bundle.EnforcePolicy, bundle.UseTaskScheduler);
                RefreshStatus();
                MessageBox.Show("Installed successfully! Default wallpaper will reset automatically on startup/logon.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Install failed: " + ex.Message,
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                Program.SafeDeleteFile(tempImg);
            }
        }

        private void OnApplyNowClick(object sender, EventArgs e)
        {
            ApplyBundledWallpaper(true);
        }

        private void ApplyBundledWallpaper(bool showFeedback)
        {
            try
            {
                WallpaperConfig cfg = Program.LoadActiveConfig();
                if (cfg != null && !string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
                {
                    string styleToUse = !string.IsNullOrEmpty(cfg.Style) ? cfg.Style : bundle.Style;
                    Program.ApplyWallpaper(cfg.ImagePath, styleToUse);
                }
                else
                {
                    // Persist under %LocalAppData% so Windows never points at a deleted temp file.
                    string persistentImg = Program.ExtractEmbeddedWallpaperToPersistent(bundle.ImageExt);
                    Program.ApplyWallpaper(persistentImg, bundle.Style);
                }

                if (showFeedback)
                {
                    MessageBox.Show("Bundled wallpaper applied!",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
            }
            catch (Exception ex)
            {
                if (showFeedback)
                {
                    MessageBox.Show("Failed to apply wallpaper: " + ex.Message,
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            bool shouldClose;
            if (UiActions.UninstallWithElevation(out shouldClose))
            {
                if (shouldClose)
                {
                    Close();
                    return;
                }
                RefreshStatus();
            }
        }

        private void OnLockSettingsClick(object sender, EventArgs e)
        {
            if (UiActions.LockSettingsWithElevation(bundle.AllUsers, bundle.LockScreen, bundle.EnforcePolicy))
            {
                chkLockOnInstall.Checked = true;
                RefreshStatus();
            }
        }

        private void OnUnlockSettingsClick(object sender, EventArgs e)
        {
            bool unlocked = UiActions.UnlockSettingsWithElevation("Click 'Lock Settings' and 'Apply Wallpaper Now' when finished.");
            RefreshStatus();
            if (unlocked)
            {
                chkLockOnInstall.Checked = false;
            }
        }
    }
}
