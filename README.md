<p align="center">
  <img src="menu/Logo.png" width="92" alt="Kunci folder with a padlock">
</p>

<h1 align="center">Kunci</h1>

<p align="center">
  Password-protect a folder on Windows 11 and open it from File Explorer.
</p>

<p align="center">
  <strong><a href="https://github.com/jackalwyssad/kunci/releases/latest/download/Kunci.exe">Download Kunci for Windows x64</a></strong>
  &nbsp; · &nbsp;
  <a href="#add-kunci-to-the-right-click-menu">Explorer integration</a>
  &nbsp; · &nbsp;
  <a href="https://github.com/jackalwyssad/kunci/releases/latest">Release notes and checksums</a>
</p>

Kunci encrypts each file in a local folder and puts a padlock shortcut in its place. Double-click the shortcut and enter your password to restore the folder at its original path. **It stays unlocked until you explicitly lock it again.**

<p align="center">
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.3.0/docs/home.png" width="44%" alt="Lock a folder in Kunci using Select folder or drag and drop">
  &nbsp;
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.3.0/docs/unlock.png" width="44%" alt="Unlock folder prompt for Travel photos with a password field">
</p>

**Windows 11 x64** · Local NTFS drives · .NET Framework 4.8 · English interface

## Try it with a sample folder

> [!IMPORTANT]
> Keep a separate, protected backup. After verifying the encrypted data, Kunci removes the original plaintext files. A lost password cannot be reset.

1. Save [Kunci.exe](https://github.com/jackalwyssad/kunci/releases/latest/download/Kunci.exe) somewhere permanent, outside the folder you want to lock. The shortcuts point to this executable.
2. Create a test folder with a few copies of files. Close those files, then drag the folder into Kunci or choose **Select folder**.
3. In the [**Create a password** window](docs/create.png), enter the same unique password in both fields. Use at least 12 characters. Check the box to confirm you have a backup and agree to remove the originals, then click **Lock folder**.
4. Wait for **Folder locked**. Choose **Show shortcut** and double-click the padlock icon.
5. Enter your password and click **Unlock folder**. Kunci verifies the files and opens the restored folder in Explorer. The shortcut and encrypted store disappear after successful cleanup.
6. Close Kunci and reopen your folder. It behaves like any other Windows folder. To protect it again, drag it into Kunci or choose **Lock with Kunci** from the [right-click menu](#add-kunci-to-the-right-click-menu).

If the original path is occupied, move or rename the conflicting item before retrying. Kunci stops to protect the existing files.

## Add Kunci to the right-click menu

<img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.3.0/docs/explorer.png" width="265" align="right" alt="Lock with Kunci directly below Properties in the Windows 11 context menu">

Open Kunci and check **Show Kunci in the folder context menu**. Right-click one folder and choose **Lock with Kunci** to open the password form.

The checkbox enables the command under **Show more options**. Install the optional extension once to put the command directly in the **first Windows 11 menu**, as pictured. If you installed an earlier extension, update it to v0.3.0 or later for the English menu label.

1. Download [KunciMenu.msix](https://github.com/jackalwyssad/kunci/releases/latest/download/KunciMenu.msix) from the same release as the app.
2. Verify the file against the release checksum. Open **Windows PowerShell as administrator** in the directory containing the package.
3. Run the following command.

```powershell
Add-AppxPackage -Path .\KunciMenu.msix -AllowUnsigned
```

The app and extension are unsigned. Windows requires administrator approval for this extension. The standalone app and classic menu run with regular user permissions.

Clear the checkbox to hide both commands. The optional extension is a separate Windows package. To remove only that package, run the following in Windows PowerShell.

```powershell
Get-AppxPackage -Name Kunci.ExplorerMenu | Remove-AppxPackage
```

<br clear="right">

## Where your files live

If you lock a folder named `Photos`, Kunci creates two items beside each other.

| Item | Purpose |
| --- | --- |
| `Photos.lnk` | The shortcut that opens the password prompt. Explorer normally displays it as **Photos**. |
| `Photos.kunci\` | The hidden folder containing the encrypted index and file data. Keep this entire folder with its original name. |

**Back up a locked folder.** In Explorer, enable **View → Show → Hidden items**. Copy the entire `Photos.kunci` folder to a separate location while it is locked. A shortcut alone contains no data. Test a copy of the backup in a separate location. Unlocking converts that copy into a normal folder.

**Open a folder with a missing shortcut.** Choose **Find locked folder**, select the directory containing `Photos.kunci`, and enter your password. If you moved the executable, remove only the broken `.lnk` first, then enable the menu again from the new location.

**Resume after an interruption.** If Windows or Kunci stops during a file operation, ordinary files may remain in `Transisi` or `Sementara`. Reopen the shortcut with the same password. If Kunci reports conflicting files or incomplete cleanup, preserve the entire store and restored folder before resolving the conflict.

**Upgrade from v0.1 or v0.2.** Save your work and close the old Kunci windows. Replace `Kunci.exe` at the same location. Existing shortcuts and passwords still work. Launch the new app once to update the classic menu label if you had it enabled. Update the [optional extension](#add-kunci-to-the-right-click-menu) separately for the first Windows 11 menu. Kunci keeps the previous encrypted snapshot if an interrupted v0.1 session contains edits.

## Uninstall Kunci

Choose **Uninstall Kunci** on the home screen or select **Kunci** in Windows **Settings → Apps → Installed apps** after enabling the menu or locking your first folder. Kunci asks for each recorded folder's password and restores it before offering the final removal confirmation. Each successful restore takes effect immediately, even if you cancel later.

Kunci saves folder paths for the current Windows account using Windows data protection (DPAPI). Keep locked folders at their original paths and reconnect any missing drives before uninstalling. Manually open older v0.1 folders and copies that were never registered on this account. The uninstaller removes the executable and disables its folder menu. The optional Explorer package has its own removal command above.

Directly deleting the portable executable bypasses this workflow. Encrypted folders still require the password. Download Kunci again and use **Find locked folder** to restore them.

## Security and limits

- **While locked**, AES-256-GCM protects file contents and the index containing filenames and folder structure. The top-level name, approximate sizes, and object count remain visible. Anyone with delete permission can still destroy the encrypted files.
- **After unlocking**, anyone with Windows access to the restored folder can read the files. Closing Kunci or locking your Windows session leaves the folder unlocked. Other apps may retain temporary copies. Normal deletion does not securely erase old disk contents.
- **Format v1** uses Windows CNG, PBKDF2-HMAC-SHA256 with 600,000 iterations and a random 32-byte salt, per-object keys derived with HMAC-SHA256, and authenticated blocks up to 1 MiB. This early release has not had an independent security audit.
- **Storage** requires a fixed local NTFS drive and enough free space for another copy of your files plus metadata. Use a private folder outside cloud sync. Unlocking reads the whole folder.
- **Compatibility** excludes links, system files, read-only files, files in use, and extra NTFS streams such as download-origin metadata. The limits are 200,000 entries, a 32 MiB index, and 243 characters per working path. Kunci preserves names, contents, structure, and modification times. Custom NTFS permissions, creation times, and display attributes may change.

## Build from source

Run these commands from the repository root in Windows PowerShell on an x64 Windows desktop with .NET Framework 4.8 and WPF.

```powershell
.\build.ps1          # Build Kunci.exe
.\build.ps1 -Test    # Build and run the file, UI, and shortcut checks
```

Tests use generated folders inside `.build`. The UI checks need an interactive desktop session.

To build the optional Windows 11 extension, add Zig 0.14.1 and the Windows SDK's MakeAppx tool to PATH, then run `.\menu\build-menu.ps1`. The script accepts `-Zig` and `-MakeAppx` for explicit tool paths. The [native Explorer command](menu/KunciMenu.cpp) forwards the selected folder to the same password form as the classic menu.

## Report a problem

[Open an issue](https://github.com/jackalwyssad/kunci/issues/new) with your Windows version, Kunci release, and steps to reproduce using sample files. Keep passwords, private paths, personal files, and encrypted stores out of public reports.
