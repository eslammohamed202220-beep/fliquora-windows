# Reporting security issues

Please use GitHub's private vulnerability reporting (**Security → Report a vulnerability**) on this repository. Do not post exploit files, personal documents or private paths in public issues.

Include the app version, Windows version, affected operation, a minimal synthetic sample if possible, and the expected and actual behavior. This is a volunteer project with no support SLA.

Processing is local. The media and PDF decoding libraries are native attack surfaces and must be kept current. Normal use needs no administrator access. ZIP and installer extraction reject paths outside their destination. Crash diagnostics can include file paths, so review and redact them before sharing.
