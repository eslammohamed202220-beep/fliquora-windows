# Licensing

Original Fliquora source code, documentation and artwork are released under the [MIT License](../LICENSE).

## Third-party components

Dependencies keep their own licenses. The full list and license texts are in [Notices](../Notices/README.md). Points to know before redistributing a build:

- **FFmpeg / FFprobe** are GPLv3 and are not stored in this repository. `Installer/Prepare-Media.ps1` downloads a checksum-pinned build, and Fliquora runs it as a separate program. Anyone distributing a package that contains these executables must meet the GPLv3 corresponding-source obligations for that exact build and its linked libraries. A link to upstream is not claimed to be enough.
- **Microsoft Visual C++ runtime DLLs** in `Assets/Native` are unmodified Microsoft files under Microsoft's redistribution terms. The MIT License does not apply to them.
- **Tesseract models and font** in `Assets/Ocr` are Apache-2.0.

Fliquora versions 1.5.3 to 1.11.0 were earlier distributed under a proprietary license. The MIT License applies to the source in this repository.
