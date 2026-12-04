# Classroom Wallpaper Reset

A lightweight, zero-dependency Windows utility that automatically restores your default classroom wallpaper every time Windows starts up or a student logs in.

## Features
- **Single-File Installer Builder**: Package your chosen wallpaper image, display style, install scope, and lock setting into a single `.exe` file that you can copy to all 75 classroom PCs.
- **Clean 1-Screen Setup Wizard**: Running the generated single-file `.exe` on a classroom PC shows a simple setup wizard with **Install**, **Uninstall**, **Apply Wallpaper Now**, **Lock Settings**, and **Unlock Settings** buttons plus live status.
- **Runs automatically at startup/logon** for all users on the PC (`HKLM\...\Run`) or just the current user (`HKCU\...\Run`).
- **Works with any image** (`.jpg`, `.png`, `.bmp`) or the built-in Windows default wallpaper.
- **Zero extra software needed**: compiled for .NET Framework 4.x, which is built into Windows 10 and Windows 11.
- **Settings Lock & Unlock (For Inspections)**: Lock Windows Settings (`NoChangingWallPaper` policy) so students cannot change the wallpaper, and use **Unlock Settings** anytime during an inspection to temporarily set any wallpaper in Windows Settings without uninstalling.

## Deploying to 75 PCs (Single-File Installer)
1. Open `dist\ClassroomWallpaperReset.exe` on your main PC.
2. Click **Browse...** to choose your school/classroom wallpaper (or click **Win Default**).
3. Choose **Display Fit** (e.g., `Fill`), **All Users (Admin - Recommended)**, and check/uncheck **Also lock Windows Settings on install**.
4. Click **Build Single-File Installer (.exe)...** and save it (for example, `ClassroomWallpaperSetup.exe`).
5. Copy that **single `.exe` file** to a USB drive or network share and run it on each of the 75 PCs:
   - Click **Install** (and approve the Administrator UAC prompt if shown).
   - During an inspection, open the `.exe` and click **Unlock Settings (For Inspection)** to temporarily allow changing the wallpaper in Windows Settings.
   - After inspection, click **Lock Settings (Block Changes)** and **Apply Wallpaper Now** (or restart the PC).

## Option 2: Multi-File USB Script (`deploy_classroom.bat`)
1. Copy `dist\ClassroomWallpaperReset.exe` and `dist\deploy_classroom.bat` onto a USB flash drive.
2. *(Optional)* Put your custom wallpaper image in the same folder on the USB drive and name it `wallpaper.jpg` (or `wallpaper.png`). If omitted, it uses the built-in Windows default wallpaper.
3. On each classroom PC, right-click `deploy_classroom.bat` and choose **Run as administrator**.

## Command-Line Options
```bat
ClassroomWallpaperReset.exe --install --all-users --image "C:\path\to\wallpaper.jpg" --style Fill
ClassroomWallpaperReset.exe --install --all-users --image "C:\path\to\wallpaper.jpg" --style Fill --lock
ClassroomWallpaperReset.exe --build-installer --all-users --lock --image "C:\path\to\wallpaper.jpg" --style Fill --out "ClassroomWallpaperSetup.exe"
ClassroomWallpaperReset.exe --lock-policy --all-users
ClassroomWallpaperReset.exe --unlock-policy
ClassroomWallpaperReset.exe --apply
ClassroomWallpaperReset.exe --uninstall
```

Valid `--style` values: `Fill`, `Fit`, `Stretch`, `Tile`, `Center`, `Span`.

## Where Files Are Stored When Installed
- **All Users (Admin)**:
  - Executable: `C:\Program Files\ClassroomWallpaperReset\ClassroomWallpaperReset.exe`
  - Image & Config: `C:\ProgramData\ClassroomWallpaperReset\`
  - Startup Entry: `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\ClassroomWallpaperReset`
- **Current User Only**:
  - Files: `%LocalAppData%\ClassroomWallpaperReset\`
  - Startup Entry: `HKCU\SOFTWARE\Microsoft\Windows\CurrentVersion\Run\ClassroomWallpaperReset`

## Building from Source
Run `build.bat` (uses Windows' built-in .NET Framework `csc.exe`, no Visual Studio required).
