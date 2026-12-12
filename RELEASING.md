# Publishing a release

Review ownership and choose licensing terms before public distribution. No license is granted by this template. Check the source for personal information and confirm that no Autodesk DLLs are staged.

Run build.ps1 with the .NET 10 SDK and complete the manual tests in README.md. Tag v0.8.1. Attach the setup EXE, manual ZIP and SHA256SUMS.txt from dist to a GitHub prerelease until hardware testing passes. If signing setup, regenerate the checksums after signing.
