# Releasing Gladius

GitHub releases contain one download: `Gladius-<version>-Setup.exe`.
Inno Setup installs the PyInstaller onedir bundle per user, registers an
uninstaller, and creates a Start menu shortcut with an optional desktop shortcut.
Python is bundled. User wallpapers and configuration are preserved on uninstall.

## Build and verify

Install Python 3.12.10, dependencies, and Inno Setup 6:

```powershell
python -m pip install -r requirements.txt -r requirements-dev.txt
winget install --id JRSoftware.InnoSetup --exact
python -m unittest test_gladius test_packaging -v
python packaging/build.py
```

The build includes dependency notices and exact source locations. Changing
PySide6 requires updating the pinned source versions in `collect_licenses.py`.
The unused GPL-only virtual keyboard plugin is excluded from the bundle.
The installer is unsigned; Windows may show an unknown-publisher warning.

Before publishing, install the setup executable, verify the installed app and
shortcuts, rerun it to check upgrades, and verify uninstall removes program files
while preserving user data. Keep test logs in the gitignored `.local/` directory.

## Publish

1. Update `__version__` in `gladius.py` for subsequent releases.
2. Commit reviewed files and push the release commit.
3. Tag that commit `v<version>` and push the tag.
4. `.github/workflows/release.yml` tests, builds, smoke-tests, and publishes the
   setup executable. It stages winget manifests as an Actions artifact.

The `.sha256` file is local/CI verification metadata, not a GitHub release asset.
GitHub also supplies its automatic source archives.

## Submit to winget

```powershell
python packaging/render_manifests.py --from-dist
winget validate --manifest dist/manifests/winget
```

Use the SHA256 of the exact installer published on GitHub, not another build.
Submit the three manifest files under
`manifests/b/BrianZodd/Gladius/<version>/` in `microsoft/winget-pkgs`.
The submission needs Microsoft's validation and review before the package is
available. Users then install with `winget install --id BrianZodd.Gladius --exact`.
The old portable Scoop template is retained for reference but is not rendered
or published by this installer release flow.

## Updates

Download and run the newer installer. Its stable AppId upgrades the existing
installation. After winget acceptance, `winget upgrade BrianZodd.Gladius` is also
available. Gladius checks for releases without delaying startup and never
replaces its own running executable.
