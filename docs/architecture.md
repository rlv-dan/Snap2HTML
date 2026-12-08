# Architecture

## Source files

- `Snap2HTML/Program.cs` starts the WinForms application.
- `Snap2HTML/frmMain.cs` handles input selection, output selection, settings, and processing setup.
- `Snap2HTML/frmMain.Designer.cs` defines the form controls, including **Create Snapshot** and **Import EFU...**.
- `Snap2HTML/frmMain_BackgroundWorker.cs` runs generation on a background thread.
- `Snap2HTML/Models.cs` contains `SnappedFile`, `SnappedFolder`, `SnapSettings`, `SnapError`, and output metadata.
- `Snap2HTML/EfuImporter.cs` reads Everything EFU records and reconstructs `SnappedFolder` / `SnappedFile` data.
- `Snap2HTML/Utils.cs` supplies timestamps, natural sorting, JSON, base-36 output, and path helpers.
- `Snap2HTML/template.html` is the unchanged output template. It consumes `WriteJavascriptContentArray` output in data format V2.

## Shared pipeline

```text
Live filesystem scan -> GetContent() ---------+
                                              +-> List<SnappedFolder> -> WriteJavascriptContentArray() -> HTML
Everything EFU file -> GetContentFromEfu() ---+
```

`GetContent` recursively enumerates a live directory. `GetContentFromEfu` instead imports an existing EFU inventory. Both feed the same sorting, totals, metadata, and HTML-generation code. `settings.rootFolder` names a single inventory root; EFU mode infers root(s) from imported directory paths rather than relying on EFU record order. Single-root output uses the existing metadata path. Multi-root inventories are emitted as separate per-root V2 sequences with local folder IDs and per-root `sourceDir`, `numFiles`, `numDirs`, and `totBytes`; `template.html` renders its existing multi-root mode. `settings.efuFile`, when non-empty, selects EFU mode; empty retains original scanning.

## EFU reconstruction

EFU CSV records identify directories with Windows attribute bit `16`. Full paths are normalized to backslashes and Windows drive-root form (`E:\`). Parents are synthesized when absent, case-insensitive duplicates are ignored, malformed rows are skipped with warnings, and natural ordering matches `OrderByNatural`. Per-folder `Size` is the sum of direct file sizes; `DeepSize` is recursive. FILETIME values (100-nanosecond intervals since 1601 UTC) are converted to the existing integer Unix timestamps used by Snap2HTML. No original filesystem access is needed.

File links retain `settings.linkRoot`; display and search never depend on source files existing. The original drive or mapped root must exist only when the user actually opens a generated link.

## Failure handling

Fatal EFU read/format errors and output/template errors report a message. Non-fatal malformed/duplicate rows produce warnings. Orphan output entries are guarded rather than throwing, and synthesized EFU parents prevent missing-parent failures. Existing scan cancellation and scan error reporting remain in place.
