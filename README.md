# Driver Times 2

Driver Times 2 is a cooperative online arcade racer for PC. Two players share one
goofy double-decker car: one player steers, the other controls the pedals.

This repository is the Unity project for the game. It is currently at the start of
Milestone 0 (online shared-vehicle spike), so there is no gameplay scene yet.

## Technology

- Unity 6.3 LTS, pinned to `6000.3.12f1`
- Netcode for GameObjects `2.14.0`
- Unity Transport `2.7.4`
- Unity Multiplayer Services `2.5.0` (Relay)
- Git LFS for binary assets

## Requirements

- [Unity Hub](https://unity.com/download)
- Unity Editor `6000.3.12f1`
- Git
- Git LFS

## Getting started

1. Install Git LFS and initialize it once on your machine:

   ```powershell
   git lfs install
   ```

2. Clone the repository:

   ```powershell
   git clone https://github.com/adrianfoghis/GEF_Project.git
   cd GEF_Project
   ```

3. In Unity Hub, choose **Add project from disk** and select the repository root
   (the folder containing `Assets`, `Packages`, and `ProjectSettings`).

4. Open the project with Unity `6000.3.12f1`. The first open restores packages and
   imports assets, which can take a few minutes.

## Running the project

The project currently opens to an empty scene because the first gameplay scene is
added by the following milestone tasks. To verify the setup:

1. Open the project in the Unity Editor.
2. Wait for package restore and asset import to finish.
3. Confirm the Console has no package or compilation errors.
4. Once a gameplay scene is available, open it from `Assets/Scenes` and press
   **Play**.

## Repository layout

```text
Assets/
  Art/        Models, textures, materials, and visual assets
  Audio/      Music and sound effects
  Prefabs/    Reusable GameObjects and networked prefabs
  Scenes/     Unity scenes
  Scripts/    Gameplay and networking code
  UI/         UI assets, styles, and layouts
Packages/     Unity package manifest and lock file
ProjectSettings/  Unity project configuration
```

## Development notes

- Keep Unity's `.meta` files in version control.
- Add binary assets through Git LFS; the rules are in `.gitattributes`.
- Do not commit `Library`, `Temp`, `Logs`, or `UserSettings`.
