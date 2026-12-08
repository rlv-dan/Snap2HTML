# Setup

## Run packaged builds

Portable releases contain `Snap2HTML.exe`, `Snap2HTML.exe.config`, `template.html`, documentation, and license/readme files. Unzip and run `Snap2HTML.exe`. No source drive is needed for EFU inventory rendering. .NET Framework 4.8 or later must be installed.

## Build from source

Clone this repository on Windows, then run:

```powershell
msbuild Snap2HTML.sln -p:Configuration=Release -restore
```

Requirements:

- .NET Framework 4.8 targeting pack
- MSBuild 17 / Visual Studio 2022 Build Tools (or compatible full MSBuild)
- No NuGet packages or new application dependencies are required
- `Microsoft.VisualBasic` from the .NET Framework base class library is referenced for streaming CSV parsing

The output is `Snap2HTML/bin/Release/`. `template.html`, `ReadMe.txt`, `RedeMeDev.txt`, and copied content are emitted beside `Snap2HTML.exe`.

## EFU test data

Export an Everything EFU file in Voidtools Everything. The expected header is:

```csv
Filename,Size,Date Modified,Date Created,Attributes
```

Do not convert FILETIME values, directory attributes, quoting, or blank directory sizes; import reads the Everything export directly.

No environment variables, API keys, network services, or repository secrets are needed.
