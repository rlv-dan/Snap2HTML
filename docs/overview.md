# Snap2HTML

Snap2HTML creates a single interactive HTML inventory of files and folders. The output preserves the existing tree, navigation, search, sorting, size, timestamp, hierarchy, and file-link features without requiring the original files or directories to remain available.

## Inputs

- **Live scan:** choose an existing drive or folder and scan it.
- **Everything EFU import:** choose an EFU inventory exported by Voidtools Everything and import it without rescanning or requiring the source drive.

Both inputs produce the same HTML format. See [EFU import](efu-import.md).

## Build requirements

- Windows
- .NET Framework 4.8 or later
- Visual Studio 2022 Build Tools or Visual Studio with C# / .NET desktop development, or another MSBuild installation with .NET Framework targeting packs

## Project shape

The C# WinForms application targets .NET Framework 4.8. `template.html` is copied unchanged beside the executable; generated output needs no web server or network connection.
