# unity-project-template

_Last updated December 28th, 2026_

A Unity project template for Heynow Games.

> **New to this template?** Read the [Turn-Based Game How-To Guide](docs/TurnBasedGameGuide.md) for a step-by-step walkthrough from cloning the template to modeling rules, testing, URP defaults, and shipping WebGL.

I like seperating my game logic from UI. This template represents the current state of my understanding on how to make that separation in a Unity project. Here's what it has:

1. **Unity 6.3 LTS (`6000.3.30f1`)** sample project at `{clone-root}/Project` configured with **URP (17.3.0)**, Linear color space, 4x MSAA, Neutral tonemapping, **Unity Input System**, **TextMeshPro**, and Lurking-Ninja's `_Project/` folder layout. (Ref: [This Unity Forum Post](https://forum.unity.com/threads/mature-project-folder-structure.654694/))
2. **Separated pure C# `GameEngine`** at `{clone-root}/GameEngine/src` (`netstandard2.1`, zero Unity dependencies). Unity consumes it as a compiled `.dll` plugin under `Project/Assets/_Project/Plugins`. There is no singleton: each `new GameEngine()` owns its own private store, so the only way to mutate state is `Move()`, which records every accepted move.
3. **[cs-util-com/cscore](https://github.com/cs-util-com/cscore)**'s Redux-like [Immutable Datastore](https://github.com/cs-util-com/cscore#immutable-datastore) for model, store, actions, and reducers.
4. **.NET 10 tooling & linting** (`global.json`, `Directory.Build.props` with `Nullable`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, and `TreatWarningsAsErrors`, plus `.editorconfig` and pinned NuGet versions) unified under `unity-project-template.sln`.
5. **xUnit unit tests** at `{clone-root}/GameEngine/test` (`net10.0`) covering rules, seeded matches, and record/replay, plus **Unity EditMode & PlayMode tests** under `Project/Assets/_Project/Tests/`.
6. **Headless Console app** at `{clone-root}/Console` (`net10.0`) that drives `GameEngine` without Unity.
7. **WebGL build tools & local server**: `WebBuildTools.cs` (menu + batchmode, gzip + hashed filenames), an unbranded responsive page template (`Project/Assets/WebGLTemplates/Template/index.html`), `scripts/build-webgl.sh`, and `WebBuildServer/` (`net10.0`) for serving `.unityweb` files locally with proper `Content-Encoding: gzip` and `Content-Type` headers.
8. **Release workflow**: `changelog.d/` fragments, `scripts/changelog-fold.sh`, and `CHANGELOG.md`.
9. An example `omnisharp.json` file (`example.omnisharp.json`) for consistent coding style.

Have a look at the merged PR descriptions for some further details about these features.

## Capsule example

The engine is a tiny capsule game used to exercise recording and playback. The Unity scene `Project/Assets/Scenes/CapsuleScene.unity` plays the game and plays recordings back with a transport bar. It uses the same recording format and the same step-based replayer as the console, so it is a small place to work out how playback should look before it lands in a full game.

**Start every new match with a new engine instance, never a reused one.** Call `new GameEngine()` or `new GameEngine(seed)` for each match. Replay also constructs its own fresh engine from the recorded seed.

### Rules

Named constants in `GameEngine`:

| Constant | Value | Meaning |
| --- | --- | --- |
| `BoardSize` | 5 | 5x5 board, origin at the top-left |
| `StartX`, `StartY` | 2, 2 | Capsule starts in the center |
| `StartSize` | 2 | Opening size |
| `WinSize` | 5 | Reach this size to win |
| `ShrinkEveryMoves` | 6 | Shrink by 1 after this many accepted moves without eating |
| `FoodCount` | 1 | One food on the board; it respawns on a random empty square after being eaten |
| `AllowDiagonals` | false | Moves are north, south, east, west only |

Front ends send moves. The engine decides eating, growing, shrinking, winning, and losing. A move off the board is rejected and leaves state unchanged. A move after the game is over is also rejected. Losing happens when size shrinks from 1 to 0.

Randomness comes from an engine-owned SplitMix64 generator (`GameRng`). Its state is part of the game state. The engine does not use `System.Random`.

Every `GameEngine` starts recording in its constructor, from the opening state. There is no mid-game `StartRecording()`.

### Play, record, and replay in the console

```bash
cd Console
dotnet run
```

Useful commands:

- `n` `s` `e` `w` (or `north` `south` `east` `west`) to move
- `new` or `new 42` to start a fresh match, optionally with a seed
- `save` or `save mygame.replay.json` to write a recording
- `replay mygame.replay.json` to load that file and play it through
- `load mygame.replay.json` to inspect a recording with `step`, `back`, `goto 3`, and `play`
- `help`, `board`, `exit`

A recording is a plain JSON file storing `formatVersion`, `engineVersion`, `seed`, `initialStateHash`, each accepted move with its `stateHash`, and `finalStateHash`. `GameReplayer` exposes `CurrentStep`, `TotalSteps`, `StepForward()`, `StepBack()`, `StepTo(step)`, `CurrentStepInfo`, and `State`.

### Play and replay in Unity

Publish the GameEngine DLL into Unity:

```bash
dotnet publish GameEngine/src/GameEngine.csproj -c Debug -o Project/Assets/_Project/Plugins
```

Then open `{clone-root}/Project` in Unity 6.3 LTS and open `Assets/Scenes/CapsuleScene.unity`. Press Play.

- **Controls:** Arrow keys, WASD (via `ProjectInput` on the Unity Input System), or the on-screen direction buttons. Space plays/pauses replay, Left/Right step, and Escape exits replay.
- **UI:** Built in code using `UiTextFactory.CreateText` (TextMeshPro, defaulting to `TextOverflowModes.Truncate` to avoid missing-ellipsis warnings) and displays `Application.version`.
- **Replay:** Available after at least one move. Includes Play/Pause, Step Back/Forward, Speed (`1x`, `2x`, `0.5x`), scrubber, **Copy Game State**, **Paste Replay**, and **Exit Replay**.

## Testing

### .NET tests (GameEngine & WebBuildServer)

```bash
dotnet build unity-project-template.sln
dotnet test unity-project-template.sln --no-build
```

GitHub Actions (`.github/workflows/test.yml`) builds and tests the full solution on every pull request to `main`.

### Unity tests (EditMode & PlayMode)

Tests live under `Project/Assets/_Project/Tests/EditMode/` and `Project/Assets/_Project/Tests/PlayMode/`. Run them in the Unity Test Runner window or headlessly via batchmode:

```bash
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity   -batchmode -nographics -projectPath Project   -runTests -testPlatform PlayMode   -testResults /tmp/playmode-results.xml -logFile /tmp/playmode.log
```

Replace `PlayMode` with `EditMode` for EditMode tests. If the Unity Editor is already open on `Project/`, run batchmode against a separate clone or copy of the project so the two instances do not lock the same `Library/` folder.

PlayMode tests follow a static test-seam and teardown-reset pattern (see `CapsuleGameMB.ForceSeedForTesting` and `CapsuleGameMB.ResetTestState()` in `CapsuleScenePlayModeTests.cs`).

## WebGL builds & local server

Build from Unity (**Tools > WebGL > Build Only** or **Build and Run (Localhost)**) or from the command line:

```bash
./scripts/build-webgl.sh
```

This publishes `GameEngine` (`Release`) into `Project/Assets/_Project/Plugins` and builds a gzip-compressed, hash-named WebGL player into `Project/WebBuild/` (gitignored) using the unbranded template at `Project/Assets/WebGLTemplates/Template/index.html`.

Serve the build locally with proper gzip and inner-extension `Content-Type` headers for `*.unityweb` files:

```bash
dotnet run --project WebBuildServer -- --port 8080 --webbuild Project/WebBuild
```

Then open `http://127.0.0.1:8080/`.

## Rendering & texture defaults

- **URP 17.3.0** with Linear color space, **4x MSAA**, HDR, and `Project/Assets/_Project/Settings/DefaultVolumeProfile.asset` (**Neutral** tonemapping, no bloom spam). Main Camera keeps FXAA off.
- **Texture imports:** `Project/Assets/_Project/Editor/TextureImportDefaults.cs` automatically applies `FilterMode.Trilinear` and `anisoLevel = 8` to newly imported textures (leaving existing `.meta` settings untouched).

## Release workflow

1. Pull requests add a changelog fragment under `changelog.d/` (see `changelog.d/README.md`) instead of editing `CHANGELOG.md`.
2. Before cutting a release, bump `bundleVersion` in `Project/ProjectSettings/ProjectSettings.asset` — this updates both the in-game `Application.version` label and the WebGL page footer (`{{{ PRODUCT_VERSION }}}`).
3. Fold fragments into `CHANGELOG.md`:

```bash
scripts/changelog-fold.sh X.Y.Z "Short summary of the release."
```
