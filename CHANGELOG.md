# Changelog

All notable changes to this project will be documented in this file.

The format is based on [Keep a Changelog](https://keepachangelog.com/en/1.1.0/),
and this project adheres to [Semantic Versioning](https://semver.org/spec/v2.0.0.html).

## Unreleased
### Added
- A `ksp_ui` bundle that lets mod bundles use KSP's UI sprites without
  shipping them. UIKit points it at the game's own textures when KSP starts.
- The `io.github.ksp1retooled.uikit` Unity package, with stand-ins for the 52
  sprites that KSP's UI skins use and a **UIKit > Build Asset Bundles...**
  command for mods.
- **UIKit > Import KSP Textures...**, which shows KSP's own art on the
  stand-in sprites in the editor.
