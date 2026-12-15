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

Kunci encrypts each file in a local folder and puts a padlock shortcut in its place. Double-click the shortcut, enter your password, and edit your files in their usual apps. When you finish, lock the folder again from Kunci.

<p align="center">
  <img src="docs/home.png" width="44%" alt="Kunci home screen with the folder picker and right-click menu setting">
  &nbsp;
  <img src="docs/unlock.png" width="44%" alt="The password prompt for a locked folder">
</p>

**Windows 11 x64** · Local NTFS drives · .NET Framework 4.8 · Indonesian interface with English instructions below

## Try it with a sample folder

> [!IMPORTANT]
> Keep a separate, protected backup. After verifying the encrypted data, Kunci removes the original plaintext files. A lost password cannot be reset.

1. Save [Kunci.exe](https://github.com/jackalwyssad/kunci/releases/latest/download/Kunci.exe) somewhere permanent, outside the folder you want to lock. The shortcuts point to this executable.
2. Create a test folder with a few copies of files. Close those files, then drag the folder into Kunci or choose **Pilih folder** (Select folder).
3. Enter a unique password of at least 12 characters twice. Confirm that you have a backup and agree to removal of the originals. Click **Kunci folder** (Lock folder).
4. Wait for **Folder terkunci** (Folder locked). Choose **Tampilkan pintasan** (Show shortcut) and double-click the padlock icon.
5. Enter your password and click **Buka folder** (Open folder). Edit a file, save it, and close the document.
6. Click **Kunci kembali** (Lock again) in Kunci and wait for **Folder terkunci**. Unlock the folder once more to check your edit.

**Closing Explorer alone leaves the folder unlocked.** Closing the Kunci window or locking your Windows session triggers a lock attempt. If an app is holding a file open, close it and retry.

## Add Kunci to the right-click menu

<img src="docs/explorer.png" width="265" align="right" alt="Kunci folder ini directly below Properties in the Windows 11 context menu">

Open Kunci and check **Tampilkan Kunci di menu klik kanan folder** (Show Kunci in the folder context menu). Right-click one folder and choose **Show more options → Kunci folder ini**. This opens the password form for that folder.

To show **Kunci folder ini** directly in the **first Windows 11 menu**, as pictured, keep the checkbox enabled and install the optional extension once.

1. Download [KunciMenu.msix](https://github.com/jackalwyssad/kunci/releases/latest/download/KunciMenu.msix) from the same release as the app.
2. Verify the file against the release checksum. Open **Windows PowerShell as administrator** in the directory containing the package.
3. Run the following command.

```powershell
Add-AppxPackage -Path .\KunciMenu.msix -AllowUnsigned
```

The local build is unsigned. Windows requires administrator approval for this extension. The standalone app and classic menu run with regular user permissions.

To hide both commands, clear the checkbox in Kunci. To remove the optional package, open Windows PowerShell and run the following command.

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

**Back up a locked folder.** In Explorer, enable **View → Show → Hidden items**. Copy the entire `Photos.kunci` folder to a separate location while it is locked. A shortcut alone contains no data. Test the backup by opening a copy on a local NTFS drive.

**Recover a missing shortcut.** Choose **Cari folder terkunci** (Find locked folder), select the directory containing `Photos.kunci`, and enter your password. Kunci recreates a missing shortcut. If you moved the executable, remove only the broken `.lnk` first, then enable the menu again from the new location.

**Resume after an interruption.** If Windows or Kunci stopped during a session, ordinary files may remain in `Terbuka`, `Transisi`, or `Sementara`. Reopen the shortcut, verify your files, and lock again. If recovery reports a conflict, preserve a copy of the entire store and any open files before resolving it.

**Return to a regular folder.** Unlock, copy the contents to a new folder outside the store, verify the copy, and relock the original. The exported copy is readable without Kunci.

## Security and limits

- **While locked**, AES-256-GCM protects file contents and the index containing filenames and folder structure. The top-level name, approximate sizes, and object count remain visible. Anyone with delete permission can still destroy the encrypted files.
- **While unlocked**, the entire working copy is readable under `Photos.kunci\Terbuka\Photos` by anyone with Windows access to that location. Other apps may retain previews, temporary files, or backups. Normal deletion does not securely erase old disk contents.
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
