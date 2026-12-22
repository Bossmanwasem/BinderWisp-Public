# BinderWisp Public

A local Windows x64 collection manager for Magic cards. Scan cards or add a printing manually, organize physical storage, and export a linked trade binder PDF.

[Download the latest Windows installer](https://github.com/Bossmanwasem/BinderWisp-Public/releases/latest/download/BinderWispSetup.exe). Setup installs for the current Windows user. The collection lives separately under `%LOCALAPPDATA%\BinderWisp Public\Library`.

The desktop app checks GitHub Releases at startup, downloads newer stable installers and verifies the release asset SHA-256 before offering installation.

To publish an update, increase both version attributes in Source/AppInfo.cs and push to main. GitHub Actions builds and tests the app, compiles the custom Inno Setup installer, and publishes a versioned release.
