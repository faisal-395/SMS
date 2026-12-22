# Installer prerequisites (not committed)

Put the PostgreSQL 16 Windows installer here before compiling `setup.iss`:

    installer/redist/postgresql-16-windows-x64.exe

Download it from the official EDB page for PostgreSQL 16 (Windows x86-64) and rename it to the name above.
The installer runs it silently only on PCs that have no PostgreSQL yet.

This file is packed **inside** `SchoolMS-Setup-<version>.exe`, so a school PC needs no internet during installation.
The installer build (`build\build-installers.ps1` or `ISCC installer\setup.iss`) stops if it is missing.
