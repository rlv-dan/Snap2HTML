# Deployment

## Package

Build Release output, then copy these files into an empty `Snap2HTML-EFU` directory:

- `Snap2HTML.exe`
- `Snap2HTML.exe.config`
- `template.html`
- `ReadMe.txt`
- `RedeMeDev.txt`
- `LICENSE`
- documentation, if desired

Zip the directory. It is portable; no installer or web server is required. Keep `template.html` beside `Snap2HTML.exe`. Settings are saved in the application folder for this portable application.

A release package can also contain generated `.pdb` debugging symbols, but they are not required at runtime. Generated HTML inventories are standalone and can be moved or opened on another computer. File links point to original locations and require those originals only when opened.

## Upload

Push a feature branch to a fork and open a pull request against `rlv-dan/Snap2HTML`. Attach a built `.zip` package to a GitHub release only after testing on a clean Windows machine; a pull request does not require committing `bin`, `obj`, `dist`, generated HTML, or packaged binaries.
