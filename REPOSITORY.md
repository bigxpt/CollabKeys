# Repository and publishing notes

This repository reconstructs development history from the supplied source archives, not original Git commits. `main` contains the C# line through v0.7.9; `rust-beta` branches from that baseline and contains the uncompiled Rust migration. Historical snapshots are tagged. Commit identity is a generic source-import placeholder, not an assertion of original authorship. No remote is configured.

The latest C# snapshot is the user's current reference; the Rust beta is not a verified replacement. See the branch-specific README for build instructions and limitations. No binaries, personal settings, credentials or user diagnostics are intentionally included. No source licence was supplied; none has been invented. Keep the repository private until ownership, licensing and intended distribution have been reviewed.

To build either edition, use the instructions in README.md on the relevant branch. Preserve Cargo.lock once the Rust build creates it.
