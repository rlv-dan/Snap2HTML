# Import Voidtools Everything EFU files

Snap2HTML can build its normal interactive HTML inventory from an **Everything EFU** export instead of scanning a connected drive or folder. The source drive does not need to be present. Presentation, hierarchy, sizes, timestamps, navigation, search, sorting, and optional file links use the same output pipeline as live scans.

## Create an EFU export

In Voidtools Everything, select the files and folders to export and export/save an **EFU file list**. Snap2HTML accepts the existing Everything format; no export-format changes are needed:

```csv
Filename,Size,Date Modified,Date Created,Attributes
"E:",,134181076389403000,133273927534954288,22
"E:\accuity",0,134178222470125989,134178222239034528,16
"E:\accuity\files.zip",893714454,133686573037047432,133686572901584904,0
```

- `Filename`: full Windows path. Quoted commas, quotes, spaces, and other valid name characters are supported.
- `Size`: file size in bytes. Blank directory sizes are allowed; directory size fields are not used.
- `Date Modified`: Windows FILETIME (100-nanosecond intervals since 1601-01-01 UTC), or blank when unavailable. It is converted to Snap2HTML's existing Unix timestamps.
- `Date Created`: read past but not displayed; blank is fine.
- `Attributes`: Windows attributes. Bit `16` marks a directory. An attribute value of `0` marks an ordinary file; additional hidden/system/read-only bits do not remove an inventory entry. Drive roots such as `E:` / `E:\` are supported.

The actual EFU should contain directory and file records. If parent records are absent, Snap2HTML creates synthesized ancestors. Empty directories are retained. Blank lines, incomplete/malformed rows, invalid sizes/timestamps, unusual paths, and duplicate records are handled without crashing; skipped rows and duplicates are counted and meaningful warnings are shown. Warnings are not written as fabricated files.

## Import in Snap2HTML

1. Start `Snap2HTML.exe`.
2. Click **Import EFU...** rather than **Create Snapshot**.
3. Choose the `.efu` file in the standard Windows file picker.
4. Choose an output `.html` file in the standard save dialog.
5. The existing title, **Link files**, link-root, **Open output**, and other output options remain available where applicable. Hidden/system filtering applies to live scans; EFU import preserves records already present in Everything.

Hidden/system filtering does not depend on `E:\`; no source-path access occurs. A generated inventory can be searched and navigated while the original drive is disconnected.

## Root and hierarchy

The root is inferred from directory records and full paths, not assumed to be the first EFU row. Folder names retain their recorded casing, matching uses Windows case-insensitive semantics, separators are normalized, and trailing backslashes are removed except at drive roots. `FullPath`, `Path`, parent IDs, subdirectory IDs, natural sorting, direct sizes, recursive `DeepSize`, file/folder counts, and byte totals are regenerated for `WriteJavascriptContentArray`. Drive-root output uses `E:\`, not `E:`. `E:\` need not equal the `settings.rootFolder` used by a live scan. Inventories containing several drives, UNC roots/shares/server roots, or other top-level roots are preserved as separate roots; each root gets root-local IDs and correct per-root totals in the existing multi-root output format.

## Optional original-file links

With **Link files**, `linkRoot` retains Snap2HTML's existing URL construction. For an inventory rooted at `E:\`, `file:///E:/` can point links at original files on a machine where `E:` is available. Links are optional. The original EFU need not remain available after HTML generation, and original files need not exist for inventory rendering. If the original drive is not mounted at the same root or `linkRoot` differs, inventory browsing/search still works but opening a linked original may fail.

## Original scanning remains

**Create Snapshot** still scans a selected live directory with existing hidden/system options. The EFU feature is an additional `GetContentFromEfu` input; `GetContent`, `template.html`, and generated data format are not replaced. An empty `settings.efuFile` selects normal scanning.
