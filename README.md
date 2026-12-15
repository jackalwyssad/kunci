<p align="center">
  <img src="menu/Logo.png" width="92" alt="Kunci folder with a padlock">
</p>

<h1 align="center">Kunci</h1>

<p align="center">
  Password-protect a folder on Windows 11 and open it from File Explorer.
</p>

<p align="center">
  <strong><a href="https://github.com/jackalwyssad/kunci/releases/latest/download/KunciSetup.exe">Download Kunci Setup for Windows x64</a></strong>
  &nbsp; · &nbsp;
  <a href="#add-kunci-to-the-right-click-menu">Explorer integration</a>
  &nbsp; · &nbsp;
  <a href="https://github.com/jackalwyssad/kunci/releases/latest">Release notes and checksums</a>
</p>

Kunci encrypts each file in a local folder and stores the encrypted data in your Windows profile. Only a padlock shortcut remains in the original location, even when Explorer shows hidden items. Double-click the shortcut and enter your password to restore the folder at its original path. **It stays unlocked until you explicitly lock it again.**

<p align="center">
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.5.0/docs/home.png" width="44%" alt="Lock a folder in Kunci using Select folder or drag and drop">
  &nbsp;
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.5.0/docs/unlock.png" width="44%" alt="Unlock folder prompt for Travel photos with a password field">
</p>

**Windows 11 x64** · Local NTFS drives · .NET Framework 4.8 · English interface

## Install Kunci

1. Download [**KunciSetup.exe**](https://github.com/jackalwyssad/kunci/releases/latest/download/KunciSetup.exe) and double-click it. This one file includes the app and the Explorer extension.
2. Select [**Install and open**](docs/setup.png). Keep **Show in the main Windows 11 menu** checked for direct access when you right-click a folder.
3. Windows asks for administrator approval if it needs to install the optional extension. Choose **Yes** for the main menu. If you choose **No**, the command is still available under **Show more options → Lock with Kunci**.

Kunci opens automatically when setup finishes. You can close it and open a locked folder later by double-clicking its padlock shortcut. You can also launch **Kunci** from Start. No terminal commands, background service or startup task are needed.

Setup installs the app for your Windows account in `%LOCALAPPDATA%\Programs\Kunci`. If you skip the extension, run setup again whenever you want to add it. An existing v0.4 Explorer extension works with this version.

> [!NOTE]
> This early release is unsigned. Windows may warn about an unknown publisher. The optional extension uses Microsoft's [unsigned MSIX testing feature](https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package). Check the [release checksums](https://github.com/jackalwyssad/kunci/releases/latest/download/SHA256SUMS.txt) before installing.

## Try it with a sample folder

> [!IMPORTANT]
> Keep a separate, protected backup. After verifying the encrypted data, Kunci removes the original plaintext files. A lost password cannot be reset.

1. Create a test folder with a few copies of files. Close those files, then drag the folder into Kunci or choose **Select folder**.
2. In the [**Create a password** window](docs/create.png), enter the same unique password in both fields. Use at least 12 characters. Check the box to confirm you have a backup and agree to remove the originals, then click **Lock folder**.
3. Wait for **Folder locked**. Choose **Show shortcut** and double-click the padlock icon.
4. Enter your password and click **Unlock folder**. Kunci verifies the files and opens the restored folder in Explorer. The shortcut and encrypted store disappear after successful cleanup.
5. Close Kunci and reopen your folder. It behaves like any other Windows folder. To protect it again, drag it into Kunci or choose **Lock with Kunci** from the [right-click menu](#add-kunci-to-the-right-click-menu).

If the original path is occupied, move or rename the conflicting item before retrying. Kunci stops to protect the existing files.

## Add Kunci to the right-click menu

<img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.5.0/docs/explorer.png" width="265" align="right" alt="Lock with Kunci directly below Properties in the Windows 11 context menu">

Right-click one local folder and choose **Lock with Kunci**. Kunci opens the password form for that folder. The app can be closed when you do this.

**If the command is missing**, check **Show Kunci in the folder context menu** on the home screen. Look under **Show more options** if the optional extension is missing. Run [Kunci Setup](#install-kunci) to install the extension.

**To hide the command**, clear the checkbox on the home screen. This hides both menu entries.

**Prefer a portable copy?** Download [Kunci.exe](https://github.com/jackalwyssad/kunci/releases/latest/download/Kunci.exe) and save it in a permanent location outside any folder you plan to lock. Its shortcuts point to that file. Enable the checkbox for the classic menu. Setup includes the optional extension, so users of the installer can skip the separate MSIX download.

<br clear="right">

## Where your files live

For folders locked with v0.5 or later, the original location contains only the padlock shortcut after a successful lock. For example, locking `D:\Personal\Photos` leaves `Photos.lnk` in `D:\Personal`. Double-clicking it prompts for the password. Unlocking restores `D:\Personal\Photos` and removes the shortcut and encrypted data after verification.

Kunci stores encrypted files in `%LOCALAPPDATA%\Kunci\Vaults\<backup-id>`. Each location has a different ID, even if two folders share a name. This is persistent data. **Keep it intact.** A shortcut alone cannot restore your files. Copying the shortcut to another PC or moving the original drive does not transfer the encrypted data.

Anyone with access to your Windows account can still find or delete these files. Encryption protects their contents. The shortcut reveals the original folder name and path.

### Recovery and backups

**Missing shortcut.** Open Kunci, choose **Find locked folder**, select the original path and click **Continue**. Enter the password. If the original drive is offline, reconnect it at the same drive letter first.

**Back up a locked folder.** Open its password prompt and click **Help** to see its backup ID. Close the prompt. In Explorer, open `%LOCALAPPDATA%\Kunci\Vaults` and copy the entire folder matching that ID to a separate, protected drive. Keep the original folder name and backup ID with your backup. Never move or rename the active copy.

**Test or restore a backup.** Make a working copy on a local NTFS drive in an empty directory. Rename the working copy to the original folder name followed by `.kunci`, for example `Photos.kunci`. Drag that directory into Kunci and enter your password. Kunci restores `Photos` next to it and removes the working copy after verification. Keep the backup itself separate.

**Interrupted operation.** If Windows stops during a file operation, some files can remain readable. Kunci may use a temporary `.Kunci-….tmp` directory on the original drive when local app data is on another drive. Preserve it and the encrypted files. Reopen the padlock shortcut with the same password to resume. Preserve any remaining copies if Kunci reports a conflict.

### Upgrade from v0.4 or earlier

Close older Kunci windows before running setup. Older locks keep their adjacent `Photos.kunci` folder until you unlock them. **Do not delete this folder.** To switch to the new storage location, unlock the folder with your existing password, verify your files, then lock it again with the new app.

Setup leaves older portable executables in place. Keep an old copy until you unlock folders whose shortcuts point to it, or use **Find locked folder** in the new app. For unregistered older folders, drag the `.kunci` directory into Kunci. Kunci keeps the previous encrypted snapshot if an interrupted v0.1 session contains edits.

## Uninstall Kunci

Choose **Uninstall Kunci** on the home screen or select **Kunci** in Windows **Settings → Apps → Installed apps** after installation. Kunci asks for each recorded folder's password and restores it before offering the final removal confirmation. Each successful restore takes effect immediately, even if you cancel later.

Kunci saves folder paths for the current Windows account using Windows data protection (DPAPI). Keep the original parent directories in place and reconnect any missing drives before uninstalling. Manually open older v0.1 folders and copies that were never registered on this account. For an installation made with Kunci Setup, the uninstaller removes the installed app, its Start menu shortcut and the extension it installed. It disables the folder menu. A portable copy or a separately installed extension can remain on the PC.

Deleting the executable manually bypasses this workflow. Encrypted folders still require the password. Download Kunci again and use **Find locked folder** to restore them.

## Security and limits

- **While locked**, AES-256-GCM protects file contents and the index containing filenames and folder structure. The top-level name and path, approximate sizes and object count remain visible. Anyone with delete permission can still destroy the encrypted files.
- **After unlocking**, anyone with Windows access to the restored folder can read the files. Closing Kunci or locking your Windows session leaves the folder unlocked. Other apps may retain temporary copies. Normal deletion does not securely erase old disk contents.
- **Format v1** uses Windows CNG, PBKDF2-HMAC-SHA256 with 600,000 iterations and a random 32-byte salt, per-object keys derived with HMAC-SHA256, and authenticated blocks up to 1 MiB. This early release has not had an independent security audit.
- **Storage** requires fixed local NTFS drives. Locking requires space for the encrypted files and metadata on the local app data drive. Unlocking requires space for the restored files on the original drive. Use a private folder outside cloud sync. Unlocking reads the whole folder.
- **Compatibility** excludes links, system files, read-only files, files in use, and extra NTFS streams such as download-origin metadata. The limits are 200,000 entries, a 32 MiB index, and 243 characters per working path. Kunci preserves names, contents, structure, and modification times. Custom NTFS permissions, creation times, and display attributes may change.

## Build from source

Run these commands from the repository root in Windows PowerShell on an x64 Windows desktop with .NET Framework 4.8 and WPF.

```powershell
.\build.ps1          # Build Kunci.exe
.\build.ps1 -Test    # Build and run the file, UI, and shortcut checks
```

To build the installer on Windows 11 x64, add Zig 0.14.1 and the Windows SDK’s MakeAppx tool to PATH. Run `.\build.ps1 -Setup -Test` to build and test `KunciSetup.exe`, `Kunci.exe` and `KunciMenu.msix`. The script accepts `-Zig` and `-MakeAppx` for explicit tool paths.

Tests use generated folders inside `.build`. The UI checks need an interactive desktop session.

The [native Explorer command](menu/KunciMenu.cpp) forwards the selected folder to the same password form as the classic menu.

## Report a problem

[Open an issue](https://github.com/jackalwyssad/kunci/issues/new) with your Windows version, Kunci release, and steps to reproduce using sample files. Keep passwords, private paths, personal files, and encrypted stores out of public reports.
