# unity-project-template

_Last updated December 25th, 2026_

A Unity project template for Heynow Games.

I like seperating my game logic from UI. This template represents the current state of my understanding on how to make that separation in a Unity project. Here's what it has:

1. Unity 6.3 LTS (6000.3.30f1) sample project at `{clone-root}/Project` using Lurking-Ninja's approach for laying out the project: "I keep a `_<projectname>` folder, where my stuff lives, outside of this the plugins and assets can go haywire if they want. I don't care." (Ref: [This Unity Forum Post](https://forum.unity.com/threads/mature-project-folder-structure.654694/))
2. A "GameEngine" directory at `{clone-root}/GameEngine/src` separated completely from the Unity Project. This allows independent development and testing of the game's logic. The Unity project integrates with it via a debugable .dll Plugin. The Engine is "pure dotnet", no UI, and `netstandard2.1`. There is no singleton: each `new GameEngine()` owns its own store. Sample-scene scripts reach it through `GameEngineMB`, which creates the engine in `Awake`. Other MonoBehaviours take a serialized `gameEngine` reference, and fall back to `FindFirstObjectByType` when that reference is unset.
3. Using [cs-util-com/cscore](https://github.com/cs-util-com/cscore)'s Redux-like [Immutable Datastore](https://github.com/cs-util-com/cscore#immutable-datastore) to handle model, store, actions, and reducers.
4. xUnit.net based unit testing at `{clone-root}/GameEngine/test` (`net6.0`; `dotnet test` in that directory, or `dotnet test test.sln`). Tests cover the capsule rules, seeded matches, and record/replay.
5. A dotnet console app at `{clone-root}/Console` (`net6.0`) for interaction with the GameEngine, again, separate from Unity. Allowing for an independent "front end" to the GameEngine which validates the GameEngine as purely a backend without Unity dependencies. Run it with `dotnet run` from that directory.
6. An example `omnisharp.json` file (`example.omnisharp.json`) which can be placed at `~/.omnisharp/omnisharp.json` or in your project's tree for a consistent coding style.

Have a look at the merged PR descriptions for some further details about these features.

## Capsule example

The engine is a tiny capsule game used to exercise recording and playback. A later Unity viewer can reuse the same recording files and the same step-based replayer.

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

The existing SampleScene still has Grow and Shrink buttons. Those methods remain so that scene keeps resizing the capsule until the Unity playback view lands. They are not part of the recorded game: if Grow or Shrink changes size, `GetRecording()` throws rather than writing a file that cannot be replayed. The capsule game itself grows and shrinks from the move rules.

Every `GameEngine` starts recording in its constructor, from the opening state. There is no mid-game `StartRecording()`.

### Play, record, and replay in the console

```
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

A recording is a plain JSON file. Any front end can load it. It stores `formatVersion`, `engineVersion`, the seed, `initialStateHash`, each accepted move with its `stateHash`, and `finalStateHash`. Those hashes are required. Replay runs those moves through the normal engine on a new instance and reports the exact step where a hash differs. An engine version mismatch is reported; it is never ignored. If a step fails, the replayer stays on the last good step.

`GameReplayer` is the API a UI can drive:

- `CurrentStep` and `TotalSteps`
- `StepForward()`, `StepBack()`, `StepTo(step)` including backwards
- `CurrentStepInfo` for what happened on that step: moved, ate, grew, shrank, won, lost
- `State` for the board at the current step

Step 0 is the opening board. Going backwards rebuilds from the seed on a new engine and replays forward to the requested step.

### Tests

```
cd GameEngine/test
dotnet test
```

GitHub Actions runs the same tests on every pull request to `main`.


(this needs refinement) To put the GameEngine's .dll into the Unity project (at `{clone-root}/Project`):

```
cd {clone-root}/GameEngine/src
dotnet publish -c Debug -o ../../Project/Assets/_Project/Plugins
```
