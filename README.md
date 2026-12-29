<div align="center">

# FloatNotes

**A small always-on-top script editor for Windows.**<br>
Keep your script floating over any other window while you record, research or edit.

![Windows 10 and 11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![C# WinForms](https://img.shields.io/badge/C%23-WinForms-7C3AED)
![MIT licence](https://img.shields.io/badge/licence-MIT-green)

[Features](#features) · [Install](#install) · [Shortcuts](#shortcuts)

</div>

<p align="center"><img src="screenshots/dark.png" alt="FloatNotes, dark theme" width="420"></p>

## Features

- Always on top, adjustable transparency, global show/hide hotkey
- Autosave, multiple notes, history of older versions
- Bold, italic, underline, headings, bullet and numbered lists, highlight
- Find and replace
- Word count with estimated speaking time
- Full-screen teleprompter
- Dark and light themes
- Complex scripts such as Bangla render correctly

| Light theme with note list and find | Teleprompter |
| --- | --- |
| ![Light theme](screenshots/light.png) | ![Teleprompter](screenshots/teleprompter.png) |

## Also in Bangla · বাংলাতেও আছে

The interface is in English. Switch to Bangla from the `⋯` menu.

<img src="screenshots/bangla.png" alt="FloatNotes with the Bangla interface" width="260">

## Install

Needs Windows 10 or 11. It builds with the C# compiler that ships with Windows, so there is nothing else to install.

1. Download this repository (**Code** → **Download ZIP**) and unzip it.
2. In that folder, run:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

3. Open `FloatNotes.exe`.

## Shortcuts

| Keys | Action |
| --- | --- |
| `Ctrl+Alt+N` | Show or hide from anywhere |
| `Ctrl+N` / `F2` | New note / rename note |
| `Ctrl+L` | Note list |
| `Ctrl+F` / `Ctrl+H` / `F3` | Find / replace / next match |
| `Ctrl+B` / `I` / `U` | Bold / italic / underline |
| `Ctrl+1` | Heading |
| `Ctrl+Shift+H` | Highlight |
| `Ctrl+Shift+L` / `Ctrl+Shift+N` | Bullets / numbers |
| `Ctrl+=` / `Ctrl+-` | Text size |
| `Ctrl+P` | Teleprompter |
| `Ctrl+T` | Always on top |
| `Ctrl+[` / `Ctrl+]` | Transparency |
| `Ctrl+S` / `Ctrl+Shift+S` | Save now / save a copy |
| `Ctrl+O` | Import a file |

## Where your notes live

`Documents\FloatNotes` as `.rtf` files, with older versions in `Documents\FloatNotes\Backups`. Nothing is sent over the network.

## Test

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\build.ps1 -Test $env:TEMP
```

This builds `SelfTest.exe`. Run it with an empty data folder and an existing folder for screenshots:

```powershell
& "$env:TEMP\SelfTest.exe" "$env:TEMP\fn-data" $env:TEMP
```

## Licence

MIT
