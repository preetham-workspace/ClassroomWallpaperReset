# Classroom Wallpaper Reset

A lightweight, zero-dependency Windows utility that automatically restores your default classroom wallpaper every time Windows starts up or a student logs in.

## Features
- **Single-File Installer Builder**: Package your chosen wallpaper image, display style, install scope, and protection settings into a single `.exe` file that you can copy to all classroom PCs.
- **Clean 1-Screen Setup Wizard**: Running the generated single-file `.exe` on a classroom PC shows a simple setup wizard with **Install**, **Uninstall**, **Apply Wallpaper Now**, **Lock Settings**, **Unlock (Inspection)**, and **Background Settings** buttons plus live status.
- **Runs automatically at startup/logon** for all users on the PC (`HKLM\...\Run`) or just the current user (`HKCU\...\Run`).
- **Optional Task Scheduler trigger (All Users)**: Re-applies the wallpaper on both **logon** and **workstation unlock**.
- **Works with any image** (`.jpg`, `.jpeg`, `.png`, `.bmp`) or the built-in Windows default wallpaper.
- **Zero extra software needed**: compiled for .NET Framework 4.x, which is built into Windows 10 and Windows 11.
- **DPI-aware with app metadata & custom icon**: Renders crisply on 125%–150% scaled classroom laptops/monitors.
- **Settings Lock & Unlock (For Inspections)**:
  - Standard lock (`NoChangingWallPaper` policy) blocks changes in Windows Settings.
  - Optional **Enforce via Group Policy** (`Policies\System\Wallpaper`) also blocks browser/Photos "Set as desktop background" overrides (All Users).
  - Optional **Lock Screen lock** (`NoChangingLockScreen`) prevents Lock Screen changes (All Users).
  - **Unlock Settings** cleanly clears all active locks for inspections, and **Open Background Settings** jumps straight to `ms-settings:personalization-background`.
- **Reliable logon apply & logging**: Waits for Explorer (`Shell_TrayWnd`) instead of a fixed sleep, and writes diagnostic logs to `%LocalAppData%\ClassroomWallpaperReset\apply.log`.

## Deploying to Multiple Classroom PCs (Single-File Installer)
1. Open `dist\ClassroomWallpaperReset.exe` on your main PC.
2. Click **Browse...** to choose your school/classroom wallpaper (or click **Win Default**).
3. Choose **Display Fit** (e.g., `Fill`), **All Users (Admin - Recommended)**, and pick your protection/trigger options.
4. Click **Build Single-File Installer (.exe)...** and save it (for example, `ClassroomWallpaperSetup.exe`).
5. Copy that **single `.exe` file** to a USB drive or network share and run it on each classroom PC:
   - Click **Install** (and approve the Administrator UAC prompt if shown).
   - During an inspection, open the `.exe`, click **Unlock (Inspection)**, then click **Background Settings** to temporarily set any wallpaper (reopen Settings if it was already open).
   - After inspection, click **Lock Settings** and **Apply Wallpaper Now** (or restart the PC).

## Option 2: Multi-File USB Script (`deploy_classroom.bat`)
1. Copy `dist\ClassroomWallpaperReset.exe` and `dist\deploy_classroom.bat` onto a USB flash drive.
2. *(Optional)* Put your custom wallpaper image in the same folder on the USB drive and name it `wallpaper.jpg`, `wallpaper.jpeg`, `wallpaper.png`, or `wallpaper.bmp`. If omitted, it uses the built-in Windows default wallpaper.
3. On each classroom PC, right-click `deploy_classroom.bat` and choose **Run as administrator**.
   - Optional flags: `--lock`, `--unlock`, `--lock-screen`, `--enforce-policy`, `--task-scheduler`.

## Command-Line Options
```bat
ClassroomWallpaperReset.exe --help
ClassroomWallpaperReset.exe --install --all-users --image "C:\path\to\wallpaper.jpg" --style Fill
ClassroomWallpaperReset.exe --install --all-users --image "C:\path\to\wallpaper.jpg" --style Fill --lock --enforce-policy --lock-screen --task-scheduler
ClassroomWallpaperReset.exe --build-installer --all-users --lock --image "C:\path\to\wallpaper.jpg" --style Fill --out "ClassroomWallpaperSetup.exe"
ClassroomWallpaperReset.exe --lock-policy --all-users [--enforce-policy] [--lock-screen]
ClassroomWallpaperReset.exe --unlock-policy
ClassroomWallpaperReset.exe --open-settings
ClassroomWallpaperReset.exe --apply
ClassroomWallpaperReset.exe --uninstall [--no-self-delete]
```

Valid `--style` values: `Fill`, `Fit`, `Stretch`, `Tile`, `Center`, `Span`. Invalid flags, missing flag values, or invalid `--style` values return exit code `2`.

## Where Files Are Stored When Installed
- **All Users (Admin)**:
  - Executable: `C:\Program Files\ClassroomWallpaperReset\ClassroomWallpaperReset.exe`
  - Image & Config: `C:\ProgramData\ClassroomWallpaperReset\`
  - Startup Entry: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\ClassroomWallpaperReset`
  - Optional Scheduled Task: `ClassroomWallpaperReset` (logon & session unlock)
- **Current User Only**:
  - Files: `%LocalAppData%\ClassroomWallpaperReset\`
  - Startup Entry: `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\ClassroomWallpaperReset`
- **Diagnostic Log (all users)**:
  - `%LocalAppData%\ClassroomWallpaperReset\apply.log`

## Building from Source
Run `build.bat` (uses Windows' built-in .NET Framework `csc.exe`, no Visual Studio required).

GitHub Actions (`.github/workflows/build.yml`) builds, smoke-tests, and generates SHA-256 checksums on every push and release tag.

## Security & Antivirus Notes
- Prebuilt releases and single-file installers generated by this tool are **unsigned** executables. Because the builder invokes `csc.exe` on a temporary copy of `Program.cs`, some antivirus or EDR products may show a SmartScreen or heuristic warning.
- Generated single-file setup wizards intentionally **omit** the embedded C# source code to keep files smaller and reduce false positives.
- Verify downloaded release binaries against the accompanying `.sha256` checksum file:
  ```powershell
  Get-FileHash .\ClassroomWallpaperReset.exe -Algorithm SHA256
  ```

## Screenshots
*(Add screenshots of the Main Builder window and Setup Wizard here under `docs/` if desired.)*

## License
Released under the [MIT License](LICENSE).
