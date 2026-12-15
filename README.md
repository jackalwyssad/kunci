<p align="center">
  <img src="menu/Logo.png" width="92" alt="Kunci folder with a padlock">
</p>

<h1 align="center">Kunci</h1>

<p align="center">
  Password-protect folders on Windows 11 and take them to another PC on a USB drive.
</p>

<p align="center">
  <strong><a href="https://github.com/jackalwyssad/kunci/releases/latest/download/KunciSetup.exe">Download Kunci Setup for Windows x64</a></strong>
  &nbsp; · &nbsp;
  <a href="#use-a-folder-on-another-pc">External drives</a>
  &nbsp; · &nbsp;
  <a href="#add-kunci-to-the-right-click-menu">Explorer integration</a>
  &nbsp; · &nbsp;
  <a href="https://github.com/jackalwyssad/kunci/releases/latest">Release notes and checksums</a>
</p>

Kunci encrypts each file in a folder. Choose **Portable lock** to keep everything in one encrypted `.kunci` file on the selected drive. Turn on [**Hide locked files**](#hide-a-portable-lock) to keep the folder name out of the file listing. For a local lock, the encrypted data stays in your Windows profile and a padlock shortcut opens the password prompt. **An unlocked folder stays unlocked until you lock it again.**

<p align="center">
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.7.0/docs/home.png" width="44%" alt="Lock a folder in Kunci using Select folder or drag and drop">
  &nbsp;
  <img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.7.0/docs/unlock.png" width="44%" alt="Unlock folder prompt for Travel photos with a password field">
</p>

**Windows 11 x64** · NTFS and exFAT drives · .NET Framework 4.8 · English interface

## Install Kunci

1. Download [**KunciSetup.exe**](https://github.com/jackalwyssad/kunci/releases/latest/download/KunciSetup.exe) and double-click it. This one file includes the app and the Explorer extension.
2. Select [**Install and open**](docs/setup.png). Keep **Show in the main Windows 11 menu** checked for direct access when you right-click a folder.
3. Windows asks for administrator approval if it needs to install the optional extension. Choose **Yes** for the main menu. If you choose **No**, the command is still available under **Show more options → Lock with Kunci**.

Kunci opens automatically when setup finishes. You can close it and open a locked folder later by double-clicking its padlock shortcut. You can also launch **Kunci** from Start. No terminal commands, background service or startup task are needed.

Setup installs the app for your Windows account in `%LOCALAPPDATA%\Programs\Kunci`. If you skip the extension, run setup again whenever you want to add it. An existing v0.4 Explorer extension works with this version.

> [!NOTE]
> This early release is unsigned. Windows may warn about an unknown publisher. The optional extension uses Microsoft's [unsigned MSIX testing feature](https://learn.microsoft.com/en-us/windows/msix/package/unsigned-package). Check the [release checksums](https://github.com/jackalwyssad/kunci/releases/latest/download/SHA256SUMS.txt) before installing.

## Use a folder on another PC

<img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.7.0/docs/portable.png" width="310" align="right" alt="Create a password with Portable lock selected">

For a visible file you can double-click, leave **Hide locked files** unchecked.

1. **On the first PC**, right-click a folder on the external drive and choose **Lock with Kunci**. Confirm that **Portable lock** is checked before you enter a password. Kunci selects it for removable drives, detected USB disks and exFAT volumes. If the drive appears internal, check the box yourself.
2. Keep a separate backup. Enter a password of at least 12 characters, confirm it, check the backup box and select **Lock folder**. Leave the drive connected until you see **Folder locked**.
3. A folder named `Photos` becomes a single file named `Photos.kunci`. Keep its name. The file contains the encrypted data and index. You can copy it as a backup or safely eject the drive.
4. **On the other PC**, install Kunci v0.6 or later and double-click `Photos.kunci`. If Windows asks for an app, select Kunci or drag the file into the Kunci home screen. A different drive letter is fine.
5. Enter the same password and choose **Unlock folder**. Kunci restores `Photos` beside the file and removes that encrypted copy after verification. Lock the folder again before sharing the drive.

**Test with sample files first.** The portable workflow was tested across local NTFS volumes. Physical USB and exFAT hardware still need testing. Keep the drive connected during locking and unlocking. Use a writable location with free space for both copies.

<br clear="right">

## Hide a portable lock

<img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.7.0/docs/hidden.png" width="310" align="right" alt="Create a password with Portable lock and Hide locked files selected">

1. Back up your folder. Right-click it and choose **Lock with Kunci**. Select **Portable lock**, then **Hide locked files**. Hiding is optional.
2. Set your password and wait for **Folder locked** before disconnecting the drive. Save the short ID shown on screen. It helps you tell locks apart.
3. On any PC running Kunci **v0.7 or later**, choose **Find locked folder**. Select the ID if listed. Otherwise choose **Browse another location** if shown, then select the folder or drive that originally contained your folder and click **Search here**. For example, if you locked `E:\Trips\Photos`, select `E:\Trips` or its new drive letter.
4. Select the matching ID if there are several locks. Enter the password and choose **Unlock folder**. Kunci restores the original name and opens your folder. It stays unlocked.

The hidden directory `.Kunci-Locks` sits in the original parent folder. Each lock has its own random filename. The original folder name is inside the encrypted index. Keep the whole directory when transferring the drive. For a backup, copy the individual `.kunci` file and open the copy in an empty folder with Kunci v0.7 or later.

**Visibility depends on the file manager.** Windows marks the directory as hidden. Its name starts with a dot for Android file managers that respect this convention. Anyone with access may still see, copy or delete the encrypted files. Keep a separate backup. Kunci runs on Windows and does not display a password prompt on Android.

To change an existing portable lock, unlock it first and lock it again with your preferred settings. Older files stay where they are until you do this.

<br clear="right">

## Try it with a sample folder

> [!IMPORTANT]
> Keep a separate, protected backup. After verifying the encrypted data, Kunci removes the original plaintext files. A lost password cannot be reset.

1. For a local lock, create a test folder with copies of files on an internal NTFS drive. Close those files, then drag the folder into Kunci or choose **Select folder**.
2. In the [**Create a password** window](docs/create.png), leave **Portable lock** unchecked and enter the same unique password in both fields. Use at least 12 characters. Check the box to confirm you have a backup and agree to remove the originals, then click **Lock folder**.
3. Wait for **Folder locked**. Choose **Show shortcut** and double-click the padlock icon.
4. Enter your password and click **Unlock folder**. Kunci verifies the files and opens the restored folder in Explorer. The shortcut and encrypted store disappear after successful cleanup.
5. Close Kunci and reopen your folder. It behaves like any other Windows folder. To protect it again, drag it into Kunci or choose **Lock with Kunci** from the [right-click menu](#add-kunci-to-the-right-click-menu).

If the original path is occupied, move or rename the conflicting item before retrying. Kunci stops to protect the existing files.

## Add Kunci to the right-click menu

<img src="https://raw.githubusercontent.com/jackalwyssad/kunci/v0.7.0/docs/explorer.png" width="265" align="right" alt="Lock with Kunci directly below Properties in the Windows 11 context menu">

Right-click a folder on your PC or external drive and choose **Lock with Kunci**. Kunci opens the password form for that folder. The app can be closed when you do this.

**If the command is missing**, check **Show Kunci in the folder context menu** on the home screen. Look under **Show more options** if the optional extension is missing. Run [Kunci Setup](#install-kunci) to install the extension.

**To hide the command**, clear the checkbox on the home screen. This hides both menu entries.

**Prefer a standalone app?** Download [Kunci.exe](https://github.com/jackalwyssad/kunci/releases/latest/download/Kunci.exe) and save it in a permanent location outside any folder you plan to lock. Local padlock shortcuts point to that executable. To open a portable lock without installing Kunci, drag the encrypted file onto the home screen. Enable the checkbox for the classic menu. Setup includes the optional extension, so users of the installer can skip the separate MSIX download.

<br clear="right">

## Where your files live

**Portable locks.** The `.kunci` file contains everything needed to restore the folder with the password. A standard lock shows the original folder name in the filename. Hidden locks use a random ID. Back up the entire file and test a separate copy in an empty directory. A `.kunci` file differs from the older `.kunci` directory format.

**Local locks.** For folders locked in local mode with v0.5 or later, the original location contains only the padlock shortcut after a successful lock. For example, locking `D:\Personal\Photos` leaves `Photos.lnk` in `D:\Personal`. Double-clicking it prompts for the password. Unlocking restores `D:\Personal\Photos` and removes the shortcut and encrypted data after verification.

Kunci stores encrypted files in `%LOCALAPPDATA%\Kunci\Vaults\<backup-id>`. Each location has a different ID, even if two folders share a name. This is persistent data. **Keep it intact.** A shortcut alone cannot restore your files. Copying the shortcut to another PC or moving the original drive does not transfer the encrypted data.

Anyone with access to your Windows account can still find or delete these files. Encryption protects their contents. The shortcut reveals the original folder name and path.

### Recovery and backups

**Missing shortcut.** Open Kunci, choose **Find locked folder**, select the original path and click **Continue**. Enter the password. If the original drive is offline, reconnect it at the same drive letter first.

**Back up a local lock.** Open its password prompt and click **Help** to see its backup ID. Close the prompt. In Explorer, open `%LOCALAPPDATA%\Kunci\Vaults` and copy the entire folder matching that ID to a separate, protected drive. Keep the original folder name and backup ID with your backup. Never move or rename the active copy.

**Test or restore a local backup.** Make a working copy on a local NTFS drive in an empty directory. Rename the working copy to the original folder name followed by `.kunci`, for example `Photos.kunci`. Drag that directory into Kunci and enter your password. Kunci restores `Photos` next to it and removes the working copy after verification. Keep the backup itself separate.

**Interrupted operation.** If Windows stops during a file operation, some files can remain readable. Portable locks and local locks can use a temporary `.Kunci-….tmp` directory on the original drive. Preserve it and the encrypted files. Reopen the portable `.kunci` file or the local padlock shortcut and enter the same password to resume. Preserve any remaining copies if Kunci reports a conflict.

### Upgrade from v0.5 or earlier

Close older Kunci windows before running setup. Existing shortcuts still need the original PC. To convert a v0.5 local lock, reconnect the original drive at its previous letter, unlock the folder on that PC, verify your files, then lock it again with **Portable lock** checked.

Folders locked before v0.5 keep their adjacent `Photos.kunci` folder until you unlock them. **Do not delete this folder.** To switch to the new storage location, unlock the folder with your existing password, verify your files, then lock it again with the new app.

Setup leaves older portable executables in place. Keep an old copy until you unlock folders whose shortcuts point to it, or use **Find locked folder** in the new app. For unregistered older folders, drag the `.kunci` directory into Kunci. Kunci keeps the previous encrypted snapshot if an interrupted v0.1 session contains edits.

## Uninstall Kunci

Choose **Uninstall Kunci** on the home screen or select **Kunci** in Windows **Settings → Apps → Installed apps** after installation. Kunci asks for each recorded folder's password and restores it before offering the final removal confirmation. Each successful restore takes effect immediately, even if you cancel later.

Kunci saves lock locations and the original names of hidden locks for the current Windows account using Windows data protection (DPAPI). The portable file itself uses the folder password independently of the Windows account. Reconnect portable drives before uninstalling on the PC that locked them. If another PC has already unlocked a file, leave the restored folder in place so the first PC can recognize the change. Keep the original parent directories in place and reconnect any missing drives before uninstalling. Manually open older v0.1 folders and copies that were never registered on this account. For an installation made with Kunci Setup, the uninstaller removes the installed app, its Start menu shortcut and the extension it installed. It disables the folder menu. A portable copy or a separately installed extension can remain on the PC.

Deleting the executable manually bypasses this workflow. Encrypted folders still require the password. Download Kunci again and use **Find locked folder** to restore them.

## Security and limits

- **While locked**, AES-256-GCM protects file contents and the index containing filenames and folder structure. The storage location and approximate size remain visible. Standard locks also reveal the top-level name. Anyone with delete permission can still destroy the encrypted files.
- **After unlocking**, anyone with Windows access to the restored folder can read the files. Closing Kunci or locking your Windows session leaves the folder unlocked. Other apps may retain temporary copies. Normal deletion does not securely erase old disk contents.
- **File encryption** uses Windows CNG, PBKDF2-HMAC-SHA256 with 600,000 iterations and a random 32-byte salt, per-object keys derived with HMAC-SHA256, and authenticated blocks up to 1 MiB. This early release has not had an independent security audit.
- **Storage** supports local and removable NTFS drives and portable locks on exFAT. FAT32 and network paths are unsupported. Portable locks need space on the selected drive. A local lock requires space for the encrypted files and metadata on the local app data drive. Unlocking requires space for the restored files on the original drive. Use a private folder outside cloud sync. Unlocking reads the whole folder.
- **Compatibility** excludes links, system files, read-only files, files in use, and extra NTFS streams such as download-origin metadata. The limits are 200,000 entries, a 32 MiB index, and 243 characters per working path. Kunci preserves names, contents, structure, and modification times. Custom NTFS permissions, creation times, and display attributes may change.

## Build from source

Run these commands from the repository root in Windows PowerShell on an x64 Windows desktop with .NET Framework 4.8 and WPF.

```powershell
.\build.ps1          # Build Kunci.exe
.\build.ps1 -Test    # Build and run the file, UI, and shortcut checks
```

To build the installer on Windows 11 x64, add Zig 0.14.1 and the Windows SDK’s MakeAppx tool to PATH. Run `.\build.ps1 -Setup -Test` to build and test `KunciSetup.exe`, `Kunci.exe` and `KunciMenu.msix`. The script accepts `-Zig` and `-MakeAppx` for explicit tool paths.

Tests use generated sample folders under `.build`. The shortcut test also creates a temporary encrypted store in the local profile and verifies its removal. The UI checks need an interactive desktop session.

The [native Explorer command](menu/KunciMenu.cpp) forwards the selected folder to the same password form as the classic menu.

## Report a problem

[Open an issue](https://github.com/jackalwyssad/kunci/issues/new) with your Windows version, Kunci release, and steps to reproduce using sample files. Keep passwords, private paths, personal files, and encrypted stores out of public reports.
