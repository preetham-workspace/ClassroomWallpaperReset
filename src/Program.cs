using System;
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

namespace ClassroomWallpaperReset
{
    internal static class Program
    {
        private const string AppName = "ClassroomWallpaperReset";
        internal const string AppTitle = "Classroom Wallpaper Reset";
        private const string RunValueName = "ClassroomWallpaperReset";
        private const string RunSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
        private const string PolicySubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\ActiveDesktop";

        private const string ResourceSource = "ClassroomWallpaperReset.Source.Program.cs";
        private const string ResourceConfig = "ClassroomWallpaperReset.Embedded.config.ini";
        private const string ResourceWallpaper = "ClassroomWallpaperReset.Embedded.wallpaper";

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

        private const int SPI_SETDESKWALLPAPER = 0x0014;
        private const int SPIF_UPDATEINIFILE = 0x01;
        private const int SPIF_SENDCHANGE = 0x02;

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

        private static int HandleCli(string[] args)
        {
            BundledConfig bundle = LoadBundledConfig();

            string mode = null;
            string imagePath = null;
            string outPath = null;
            string style = bundle != null ? bundle.Style : "Fill";
            bool allUsers = bundle != null ? bundle.AllUsers : IsAdministrator();
            bool lockWallpaper = bundle != null ? bundle.LockWallpaper : false;
            bool quiet = false;
            bool silentSuccess = false;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i].Trim();
                string lower = arg.ToLowerInvariant();

                if (lower == "--apply" || lower == "/apply")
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
                else if (lower == "--quiet" || lower == "/quiet")
                {
                    quiet = true;
                }
                else if (lower == "--silent-success" || lower == "/silent-success")
                {
                    silentSuccess = true;
                }
                else if ((lower == "--image" || lower == "/image") && i + 1 < args.Length)
                {
                    imagePath = args[++i];
                }
                else if ((lower == "--style" || lower == "/style") && i + 1 < args.Length)
                {
                    style = NormalizeStyle(args[++i]);
                }
                else if ((lower == "--out" || lower == "/out") && i + 1 < args.Length)
                {
                    outPath = args[++i];
                }
            }

            if (mode == "apply")
            {
                // Brief wait so Explorer shell is ready when triggered at logon.
                Thread.Sleep(1500);
                WallpaperConfig cfg = LoadActiveConfig();
                if (cfg != null && !string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
                {
                    ApplyWallpaper(cfg.ImagePath, cfg.Style);
                    return 0;
                }

                if (bundle != null)
                {
                    string tempBundled = null;
                    try
                    {
                        tempBundled = ExtractEmbeddedWallpaperToTemp(bundle.ImageExt);
                        if (!string.IsNullOrEmpty(tempBundled) && File.Exists(tempBundled))
                        {
                            ApplyWallpaper(tempBundled, bundle.Style);
                            return 0;
                        }
                    }
                    finally
                    {
                        SafeDeleteFile(tempBundled);
                    }
                }

                string fallback = FindWindowsDefaultWallpaper();
                if (!string.IsNullOrEmpty(fallback))
                {
                    ApplyWallpaper(fallback, "Fill");
                    return 0;
                }
                return 1;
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
                        if (!quiet)
                        {
                            MessageBox.Show("Wallpaper image not found: " + (imagePath ?? "(none)"),
                                AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                        }
                        return 1;
                    }

                    Install(imagePath, style, allUsers, lockWallpaper);
                    if (!quiet && !silentSuccess)
                    {
                        MessageBox.Show("Startup wallpaper installed successfully.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet)
                    {
                        MessageBox.Show("Install failed: " + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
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
                    Uninstall(true, true);
                    if (!quiet && !silentSuccess)
                    {
                        MessageBox.Show("Startup wallpaper uninstalled.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet)
                    {
                        MessageBox.Show("Uninstall failed: " + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return 1;
                }
            }

            if (mode == "lock-policy")
            {
                try
                {
                    LockPolicy(allUsers);
                    if (!quiet && !silentSuccess)
                    {
                        MessageBox.Show("Windows Settings wallpaper policy locked.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet)
                    {
                        MessageBox.Show("Failed to lock settings: " + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return 1;
                }
            }

            if (mode == "unlock-policy")
            {
                try
                {
                    UnlockPolicy();
                    if (!quiet && !silentSuccess)
                    {
                        MessageBox.Show("Windows Settings wallpaper policy unlocked.",
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet)
                    {
                        MessageBox.Show("Failed to unlock settings: " + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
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

                    BuildSingleFileInstaller(outPath, imagePath, style, allUsers, lockWallpaper);
                    if (!quiet && !silentSuccess)
                    {
                        MessageBox.Show("Single-file installer created at:\n" + outPath,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    }
                    return 0;
                }
                catch (Exception ex)
                {
                    if (!quiet)
                    {
                        MessageBox.Show("Build installer failed: " + ex.Message,
                            AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Error);
                    }
                    return 1;
                }
            }

            return 0;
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

        internal static string NormalizeStyle(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "Fill";
            switch (raw.Trim().ToLowerInvariant())
            {
                case "center": return "Center";
                case "tile": return "Tile";
                case "stretch": return "Stretch";
                case "fit": return "Fit";
                case "span": return "Span";
                default: return "Fill";
            }
        }

        internal static void ApplyWallpaper(string imagePath, string style)
        {
            if (string.IsNullOrEmpty(imagePath) || !File.Exists(imagePath))
            {
                throw new FileNotFoundException("Wallpaper image not found.", imagePath);
            }

            string normalizedStyle = NormalizeStyle(style);
            string wallpaperStyle = "10";
            string tileWallpaper = "0";

            switch (normalizedStyle)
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

        internal static void Install(string sourceImagePath, string style, bool allUsers, bool lockWallpaper)
        {
            if (allUsers && !IsAdministrator())
            {
                throw new UnauthorizedAccessException("Administrator privileges are required to install for All Users.");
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
            string targetImage = Path.Combine(dataDir, "default_wallpaper" + ext);
            if (!string.Equals(Path.GetFullPath(sourceImagePath), Path.GetFullPath(targetImage), StringComparison.OrdinalIgnoreCase))
            {
                File.Copy(sourceImagePath, targetImage, true);
            }

            string configPath = Path.Combine(dataDir, "config.ini");
            SaveConfig(configPath, new WallpaperConfig
            {
                ImagePath = targetImage,
                Style = normalizedStyle,
                LockWallpaper = lockWallpaper
            });

            string runCmd = "\"" + targetExe + "\" --apply";
            RegistryHive hive = allUsers ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
            using (RegistryKey runKey = baseKey.CreateSubKey(RunSubKey))
            {
                runKey.SetValue(RunValueName, runCmd, RegistryValueKind.String);
            }

            SetWallpaperLock(hive, lockWallpaper);
            ApplyWallpaper(targetImage, normalizedStyle);
        }

        internal static void Uninstall(bool removeAllUsers, bool removeCurrentUser)
        {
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

                SafeDeleteDirectory(MachineDataDir);
                SafeDeleteDirectory(MachineProgramDir);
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

                SafeDeleteDirectory(UserDataDir);
            }
        }

        internal static void LockPolicy(bool allUsers)
        {
            if (allUsers)
            {
                if (!IsAdministrator())
                {
                    throw new UnauthorizedAccessException("Administrator privileges are required to lock policy for All Users.");
                }
                SetWallpaperLock(RegistryHive.LocalMachine, true);
                SyncConfigLockFlag(Path.Combine(MachineDataDir, "config.ini"), true);
            }
            else
            {
                SetWallpaperLock(RegistryHive.CurrentUser, true);
                SyncConfigLockFlag(Path.Combine(UserDataDir, "config.ini"), true);
            }
        }

        internal static void UnlockCurrentUserPolicy()
        {
            SetWallpaperLock(RegistryHive.CurrentUser, false);
            SyncConfigLockFlag(Path.Combine(UserDataDir, "config.ini"), false);
        }

        internal static void UnlockPolicy()
        {
            UnlockCurrentUserPolicy();

            if (IsAdministrator())
            {
                SetWallpaperLock(RegistryHive.LocalMachine, false);
                SyncConfigLockFlag(Path.Combine(MachineDataDir, "config.ini"), false);
            }
        }

        private static void SyncConfigLockFlag(string configPath, bool lockIt)
        {
            try
            {
                if (File.Exists(configPath))
                {
                    WallpaperConfig cfg = LoadConfig(configPath);
                    cfg.LockWallpaper = lockIt;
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

        private static bool IsHivePolicyLocked(RegistryHive hive)
        {
            try
            {
                using (RegistryKey baseKey = RegistryKey.OpenBaseKey(hive, RegistryView.Registry64))
                using (RegistryKey policyKey = baseKey.OpenSubKey(PolicySubKey, false))
                {
                    if (policyKey != null)
                    {
                        object val = policyKey.GetValue("NoChangingWallPaper");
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

            status.PolicyLockedAllUsers = IsHivePolicyLocked(RegistryHive.LocalMachine);
            status.PolicyLockedCurrentUser = IsHivePolicyLocked(RegistryHive.CurrentUser);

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

            return installPart + "\n" + policyPart;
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
            bool lockWallpaper)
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

                string wallpaperResFile = Path.Combine(workDir, "embedded_wallpaper");
                File.Copy(imagePath, wallpaperResFile, true);

                string ext = Path.GetExtension(imagePath);
                if (string.IsNullOrEmpty(ext)) ext = ".jpg";
                string imageName = Path.GetFileName(imagePath);

                StringBuilder cfgBuilder = new StringBuilder();
                cfgBuilder.AppendLine("Style=" + NormalizeStyle(style));
                cfgBuilder.AppendLine("AllUsers=" + (allUsers ? "true" : "false"));
                cfgBuilder.AppendLine("LockWallpaper=" + (lockWallpaper ? "true" : "false"));
                cfgBuilder.AppendLine("ImageExt=" + ext);
                cfgBuilder.AppendLine("ImageName=" + imageName);

                string configResFile = Path.Combine(workDir, "embedded_config.ini");
                File.WriteAllText(configResFile, cfgBuilder.ToString(), Encoding.UTF8);

                string tempOutExe = Path.Combine(workDir, "SetupOutput.exe");
                string cscArgs = string.Format(
                    "/nologo /target:winexe /platform:anycpu /optimize+ " +
                    "/out:\"{0}\" " +
                    "/reference:System.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll " +
                    "/resource:\"{1}\",{2} " +
                    "/resource:\"{3}\",{4} " +
                    "/resource:\"{5}\",{6} " +
                    "\"{1}\"",
                    tempOutExe,
                    sourceFile, ResourceSource,
                    wallpaperResFile, ResourceWallpaper,
                    configResFile, ResourceConfig);

                ProcessStartInfo psi = new ProcessStartInfo();
                psi.FileName = cscPath;
                psi.Arguments = cscArgs;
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
                SafeDeleteDirectory(workDir);
            }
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

        private static void SafeDeleteFile(string path)
        {
            try
            {
                if (string.IsNullOrEmpty(path)) return;
                if (File.Exists(path)) File.Delete(path);
                string parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrEmpty(parent) &&
                    Path.GetFileName(parent).StartsWith(AppName + "_", StringComparison.OrdinalIgnoreCase))
                {
                    SafeDeleteDirectory(parent);
                }
            }
            catch
            {
            }
        }

        private static void SafeDeleteDirectory(string path)
        {
            try
            {
                if (!Directory.Exists(path)) return;
                string currentExe = Path.GetFullPath(Process.GetCurrentProcess().MainModule.FileName);
                string targetExe = Path.GetFullPath(Path.Combine(path, AppName + ".exe"));
                if (string.Equals(currentExe, targetExe, StringComparison.OrdinalIgnoreCase))
                {
                    // Running from inside the install folder: delete non-exe files only.
                    foreach (string file in Directory.GetFiles(path))
                    {
                        if (!string.Equals(Path.GetFullPath(file), currentExe, StringComparison.OrdinalIgnoreCase))
                        {
                            try { File.Delete(file); } catch { }
                        }
                    }
                    return;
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
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }

        private static WallpaperConfig LoadConfig(string path)
        {
            WallpaperConfig cfg = new WallpaperConfig();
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
            }
            return cfg;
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
        internal static bool UninstallWithElevation()
        {
            InstallStatus status = Program.GetInstallStatus();
            if (!status.InstalledAllUsers && !status.InstalledCurrentUser &&
                !status.PolicyLockedAllUsers && !status.PolicyLockedCurrentUser)
            {
                MessageBox.Show("Classroom Wallpaper Reset is not currently installed on this PC.",
                    Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return false;
            }

            if ((status.InstalledAllUsers || status.PolicyLockedAllUsers) && !Program.IsAdministrator())
            {
                if (Program.RunElevatedSelf("--uninstall --silent-success"))
                {
                    try { Program.Uninstall(false, true); } catch { }
                    MessageBox.Show("Uninstalled successfully.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                }
                return false;
            }

            try
            {
                Program.Uninstall(true, true);
                MessageBox.Show("Uninstalled successfully.",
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

        internal static bool LockSettingsWithElevation(bool defaultAllUsers)
        {
            InstallStatus status = Program.GetInstallStatus();
            bool allUsers = status.InstalledAllUsers || (!status.InstalledCurrentUser && defaultAllUsers);

            if (allUsers && !Program.IsAdministrator())
            {
                if (Program.RunElevatedSelf("--lock-policy --all-users --silent-success"))
                {
                    MessageBox.Show("Windows Settings locked! Students can no longer change the wallpaper.",
                        Program.AppTitle, MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return true;
                }
                return false;
            }

            try
            {
                Program.LockPolicy(allUsers);
                MessageBox.Show("Windows Settings locked! Students can no longer change the wallpaper.",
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
            if (status.PolicyLockedAllUsers && !Program.IsAdministrator())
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
                "Windows Settings unlocked! You can now set any temporary wallpaper in Windows Settings (e.g., for inspection).\n\n" +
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
    }

    internal sealed class BundledConfig
    {
        public string Style { get; set; }
        public bool AllUsers { get; set; }
        public bool LockWallpaper { get; set; }
        public string ImageExt { get; set; }
        public string ImageName { get; set; }
    }

    internal sealed class InstallStatus
    {
        public bool InstalledAllUsers { get; set; }
        public bool InstalledCurrentUser { get; set; }
        public bool PolicyLockedAllUsers { get; set; }
        public bool PolicyLockedCurrentUser { get; set; }
    }

    internal sealed class MainForm : Form
    {
        private TextBox txtImagePath;
        private ComboBox cmbStyle;
        private RadioButton rbAllUsers;
        private RadioButton rbCurrentUser;
        private CheckBox chkLockWallpaper;
        private PictureBox picPreview;
        private Label lblStatus;
        private Button btnInstall;
        private Button btnUninstall;
        private Button btnApplyNow;
        private Button btnLockSettings;
        private Button btnUnlockSettings;
        private Button btnBuildInstaller;

        public MainForm()
        {
            InitializeUi();
            LoadInitialState();
        }

        private void InitializeUi()
        {
            SuspendLayout();
            Text = Program.AppTitle;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5F);
            ClientSize = new Size(580, 518);

            Label lblHeader = new Label();
            lblHeader.Text = "Configure startup wallpaper reset for this PC, or build a single-file .exe for all 75 PCs.";
            lblHeader.Location = new Point(16, 14);
            lblHeader.Size = new Size(548, 22);
            Controls.Add(lblHeader);

            Label lblImage = new Label();
            lblImage.Text = "Default Wallpaper Image:";
            lblImage.Location = new Point(16, 44);
            lblImage.Size = new Size(200, 20);
            Controls.Add(lblImage);

            txtImagePath = new TextBox();
            txtImagePath.Location = new Point(16, 66);
            txtImagePath.Size = new Size(360, 25);
            txtImagePath.TextChanged += delegate { UpdatePreview(); };
            Controls.Add(txtImagePath);

            Button btnBrowse = new Button();
            btnBrowse.Text = "Browse...";
            btnBrowse.Location = new Point(384, 65);
            btnBrowse.Size = new Size(82, 27);
            btnBrowse.Click += OnBrowseClick;
            Controls.Add(btnBrowse);

            Button btnWinDefault = new Button();
            btnWinDefault.Text = "Win Default";
            btnWinDefault.Location = new Point(472, 65);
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
            picPreview.Location = new Point(16, 102);
            picPreview.Size = new Size(280, 166);
            picPreview.BorderStyle = BorderStyle.FixedSingle;
            picPreview.SizeMode = PictureBoxSizeMode.Zoom;
            picPreview.BackColor = Color.FromArgb(32, 32, 32);
            Controls.Add(picPreview);

            Label lblStyle = new Label();
            lblStyle.Text = "Display Fit:";
            lblStyle.Location = new Point(312, 102);
            lblStyle.Size = new Size(120, 20);
            Controls.Add(lblStyle);

            cmbStyle = new ComboBox();
            cmbStyle.DropDownStyle = ComboBoxStyle.DropDownList;
            cmbStyle.Location = new Point(312, 124);
            cmbStyle.Size = new Size(252, 25);
            cmbStyle.Items.AddRange(new object[] { "Fill", "Fit", "Stretch", "Tile", "Center", "Span" });
            cmbStyle.SelectedIndex = 0;
            Controls.Add(cmbStyle);

            GroupBox grpScope = new GroupBox();
            grpScope.Text = "Install Scope";
            grpScope.Location = new Point(312, 160);
            grpScope.Size = new Size(252, 108);
            Controls.Add(grpScope);

            rbAllUsers = new RadioButton();
            rbAllUsers.Text = "All Users (Admin - Recommended)";
            rbAllUsers.Location = new Point(10, 24);
            rbAllUsers.Size = new Size(232, 22);
            rbAllUsers.Checked = true;
            grpScope.Controls.Add(rbAllUsers);

            rbCurrentUser = new RadioButton();
            rbCurrentUser.Text = "Current User only (No Admin)";
            rbCurrentUser.Location = new Point(10, 50);
            rbCurrentUser.Size = new Size(232, 22);
            grpScope.Controls.Add(rbCurrentUser);

            Label lblAdminNote = new Label();
            lblAdminNote.Text = Program.IsAdministrator()
                ? "Running as Administrator."
                : "Will prompt for Admin if All Users is picked.";
            lblAdminNote.ForeColor = SystemColors.GrayText;
            lblAdminNote.Font = new Font("Segoe UI", 8F);
            lblAdminNote.Location = new Point(10, 78);
            lblAdminNote.Size = new Size(234, 20);
            grpScope.Controls.Add(lblAdminNote);

            chkLockWallpaper = new CheckBox();
            chkLockWallpaper.Text = "Also lock Windows Settings on install (prevent students from changing wallpaper)";
            chkLockWallpaper.Location = new Point(16, 280);
            chkLockWallpaper.Size = new Size(548, 24);
            chkLockWallpaper.Checked = true;
            Controls.Add(chkLockWallpaper);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 314);
            lblStatus.Size = new Size(548, 52);
            lblStatus.BorderStyle = BorderStyle.Fixed3D;
            lblStatus.Padding = new Padding(6, 5, 6, 5);
            Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install Startup Reset";
            btnInstall.Location = new Point(16, 380);
            btnInstall.Size = new Size(220, 36);
            btnInstall.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnInstall.Click += OnInstallClick;
            Controls.Add(btnInstall);

            btnApplyNow = new Button();
            btnApplyNow.Text = "Test Now";
            btnApplyNow.Location = new Point(244, 380);
            btnApplyNow.Size = new Size(156, 36);
            btnApplyNow.Click += OnApplyNowClick;
            Controls.Add(btnApplyNow);

            btnUninstall = new Button();
            btnUninstall.Text = "Uninstall";
            btnUninstall.Location = new Point(408, 380);
            btnUninstall.Size = new Size(156, 36);
            btnUninstall.Click += OnUninstallClick;
            Controls.Add(btnUninstall);

            btnLockSettings = new Button();
            btnLockSettings.Text = "Lock Settings";
            btnLockSettings.Location = new Point(16, 426);
            btnLockSettings.Size = new Size(132, 36);
            btnLockSettings.Click += OnLockSettingsClick;
            Controls.Add(btnLockSettings);

            btnUnlockSettings = new Button();
            btnUnlockSettings.Text = "Unlock Settings";
            btnUnlockSettings.Location = new Point(156, 426);
            btnUnlockSettings.Size = new Size(136, 36);
            btnUnlockSettings.Click += OnUnlockSettingsClick;
            Controls.Add(btnUnlockSettings);

            btnBuildInstaller = new Button();
            btnBuildInstaller.Text = "Build Single-File Installer (.exe)...";
            btnBuildInstaller.Location = new Point(300, 426);
            btnBuildInstaller.Size = new Size(264, 36);
            btnBuildInstaller.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnBuildInstaller.Click += OnBuildInstallerClick;
            Controls.Add(btnBuildInstaller);

            Label lblHint = new Label();
            lblHint.Text = "Inspection tip: Click 'Unlock Settings' to temporarily allow setting any wallpaper in Windows Settings.\n" +
                           "Deployment tip: Click 'Build Single-File Installer (.exe)...' to create 1 file to copy to your 75 PCs.";
            lblHint.ForeColor = SystemColors.GrayText;
            lblHint.Font = new Font("Segoe UI", 8.25F);
            lblHint.Location = new Point(16, 470);
            lblHint.Size = new Size(548, 38);
            Controls.Add(lblHint);

            ResumeLayout(false);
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
            lblStatus.ForeColor = (status.InstalledAllUsers || status.InstalledCurrentUser)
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

            if (allUsers && !Program.IsAdministrator())
            {
                string args = string.Format(
                    "--install --all-users --silent-success --image \"{0}\" --style {1} {2}",
                    path,
                    style,
                    lockIt ? "--lock" : "--unlock");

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
                Program.Install(path, style, allUsers, lockIt);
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
            if (UiActions.UninstallWithElevation())
            {
                RefreshStatus();
            }
        }

        private void OnLockSettingsClick(object sender, EventArgs e)
        {
            if (UiActions.LockSettingsWithElevation(rbAllUsers.Checked))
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

                Cursor = Cursors.WaitCursor;
                btnBuildInstaller.Enabled = false;
                try
                {
                    Program.BuildSingleFileInstaller(dlg.FileName, path, style, allUsers, lockIt);
                    MessageBox.Show(
                        "Single-file installer created successfully!\n\n" +
                        "File: " + dlg.FileName + "\n\n" +
                        "Copy this single .exe file to your 75 PCs and run it on each PC to install.",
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
            Text = Program.AppTitle + " - Setup Wizard";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5F);
            ClientSize = new Size(560, 444);

            Label lblHeader = new Label();
            lblHeader.Text = "Classroom Wallpaper Setup Wizard - Single-file installer ready for this PC.";
            lblHeader.Location = new Point(16, 14);
            lblHeader.Size = new Size(528, 22);
            Controls.Add(lblHeader);

            picPreview = new PictureBox();
            picPreview.Location = new Point(16, 46);
            picPreview.Size = new Size(270, 166);
            picPreview.BorderStyle = BorderStyle.FixedSingle;
            picPreview.SizeMode = PictureBoxSizeMode.Zoom;
            picPreview.BackColor = Color.FromArgb(32, 32, 32);
            Controls.Add(picPreview);

            GroupBox grpBundled = new GroupBox();
            grpBundled.Text = "Bundled Configuration";
            grpBundled.Location = new Point(302, 46);
            grpBundled.Size = new Size(242, 166);
            Controls.Add(grpBundled);

            Label lblImageName = new Label();
            lblImageName.Text = "Image: " + (bundle.ImageName ?? "Bundled wallpaper");
            lblImageName.AutoEllipsis = true;
            lblImageName.Location = new Point(12, 26);
            lblImageName.Size = new Size(218, 22);
            grpBundled.Controls.Add(lblImageName);

            Label lblStyle = new Label();
            lblStyle.Text = "Display Fit: " + bundle.Style;
            lblStyle.Location = new Point(12, 52);
            lblStyle.Size = new Size(218, 22);
            grpBundled.Controls.Add(lblStyle);

            Label lblScope = new Label();
            lblScope.Text = "Scope: " + (bundle.AllUsers ? "All Users (Admin)" : "Current User only");
            lblScope.Location = new Point(12, 78);
            lblScope.Size = new Size(218, 22);
            grpBundled.Controls.Add(lblScope);

            chkLockOnInstall = new CheckBox();
            chkLockOnInstall.Text = "Lock Windows Settings on install\n(prevent student changes)";
            chkLockOnInstall.Location = new Point(12, 110);
            chkLockOnInstall.Size = new Size(218, 42);
            chkLockOnInstall.Checked = bundle.LockWallpaper;
            grpBundled.Controls.Add(chkLockOnInstall);

            lblStatus = new Label();
            lblStatus.Location = new Point(16, 226);
            lblStatus.Size = new Size(528, 54);
            lblStatus.BorderStyle = BorderStyle.Fixed3D;
            lblStatus.Padding = new Padding(6, 5, 6, 5);
            Controls.Add(lblStatus);

            btnInstall = new Button();
            btnInstall.Text = "Install";
            btnInstall.Location = new Point(16, 296);
            btnInstall.Size = new Size(204, 38);
            btnInstall.Font = new Font("Segoe UI", 9.5F, FontStyle.Bold);
            btnInstall.Click += OnInstallClick;
            Controls.Add(btnInstall);

            btnApplyNow = new Button();
            btnApplyNow.Text = "Apply Wallpaper Now";
            btnApplyNow.Location = new Point(228, 296);
            btnApplyNow.Size = new Size(162, 38);
            btnApplyNow.Click += OnApplyNowClick;
            Controls.Add(btnApplyNow);

            btnUninstall = new Button();
            btnUninstall.Text = "Uninstall";
            btnUninstall.Location = new Point(398, 296);
            btnUninstall.Size = new Size(146, 38);
            btnUninstall.Click += OnUninstallClick;
            Controls.Add(btnUninstall);

            btnLockSettings = new Button();
            btnLockSettings.Text = "Lock Settings (Block Changes)";
            btnLockSettings.Location = new Point(16, 344);
            btnLockSettings.Size = new Size(260, 36);
            btnLockSettings.Click += OnLockSettingsClick;
            Controls.Add(btnLockSettings);

            btnUnlockSettings = new Button();
            btnUnlockSettings.Text = "Unlock Settings (For Inspection)";
            btnUnlockSettings.Location = new Point(284, 344);
            btnUnlockSettings.Size = new Size(260, 36);
            btnUnlockSettings.Click += OnUnlockSettingsClick;
            Controls.Add(btnUnlockSettings);

            Label lblHint = new Label();
            lblHint.Text = "Inspection tip: Click 'Unlock Settings' to temporarily set any wallpaper in Windows Settings.\n" +
                           "Click 'Lock Settings' and 'Apply Wallpaper Now' (or restart) when inspection is over.";
            lblHint.ForeColor = SystemColors.GrayText;
            lblHint.Font = new Font("Segoe UI", 8.25F);
            lblHint.Location = new Point(16, 390);
            lblHint.Size = new Size(528, 40);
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
            lblStatus.ForeColor = (status.InstalledAllUsers || status.InstalledCurrentUser)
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
                    "--install --all-users --silent-success --style {0} {1}",
                    bundle.Style,
                    lockIt ? "--lock" : "--unlock");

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
                Program.Install(tempImg, bundle.Style, allUsers, lockIt);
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
                try
                {
                    if (!string.IsNullOrEmpty(tempImg) && File.Exists(tempImg)) File.Delete(tempImg);
                }
                catch
                {
                }
            }
        }

        private void OnApplyNowClick(object sender, EventArgs e)
        {
            ApplyBundledWallpaper(true);
        }

        private void ApplyBundledWallpaper(bool showFeedback)
        {
            string tempImg = null;
            try
            {
                WallpaperConfig cfg = Program.LoadActiveConfig();
                if (cfg != null && !string.IsNullOrEmpty(cfg.ImagePath) && File.Exists(cfg.ImagePath))
                {
                    Program.ApplyWallpaper(cfg.ImagePath, bundle.Style);
                }
                else
                {
                    tempImg = Program.ExtractEmbeddedWallpaperToTemp(bundle.ImageExt);
                    Program.ApplyWallpaper(tempImg, bundle.Style);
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
            finally
            {
                try
                {
                    if (!string.IsNullOrEmpty(tempImg) && File.Exists(tempImg)) File.Delete(tempImg);
                }
                catch
                {
                }
            }
        }

        private void OnUninstallClick(object sender, EventArgs e)
        {
            if (UiActions.UninstallWithElevation())
            {
                RefreshStatus();
            }
        }

        private void OnLockSettingsClick(object sender, EventArgs e)
        {
            if (UiActions.LockSettingsWithElevation(bundle.AllUsers))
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
