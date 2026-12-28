# unity-project-template

_Last updated December 28th, 2026_

A Unity project template for Heynow Games.

I like seperating my game logic from UI. This template represents the current state of my understanding on how to make that separation in a Unity project. Here's what it has:

1. Unity 6.3 LTS (6000.3.30f1) sample project at `{clone-root}/Project` using Lurking-Ninja's approach for laying out the project: "I keep a `_<projectname>` folder, where my stuff lives, outside of this the plugins and assets can go haywire if they want. I don't care." (Ref: [This Unity Forum Post](https://forum.unity.com/threads/mature-project-folder-structure.654694/))
2. A "GameEngine" directory at `{clone-root}/GameEngine/src` separated completely from the Unity Project. This allows independent development and testing of the game's logic. The Unity project integrates with it via a debugable .dll Plugin. The Engine is "pure dotnet", no UI, and `netstandard2.1`. There is no singleton: each `new GameEngine()` owns its own store, and the store is private, so the only way to change a game is `Move()`, which records every accepted move. The capsule scene's `CapsuleGameMB` creates the engine.
3. Using [cs-util-com/cscore](https://github.com/cs-util-com/cscore)'s Redux-like [Immutable Datastore](https://github.com/cs-util-com/cscore#immutable-datastore) to handle model, store, actions, and reducers.
4. xUnit.net based unit testing at `{clone-root}/GameEngine/test` (`net6.0`; `dotnet test` in that directory, or `dotnet test test.sln`). Tests cover the capsule rules, seeded matches, and record/replay.
5. A dotnet console app at `{clone-root}/Console` (`net6.0`) for interaction with the GameEngine, again, separate from Unity. Allowing for an independent "front end" to the GameEngine which validates the GameEngine as purely a backend without Unity dependencies. Run it with `dotnet run` from that directory.
6. An example `omnisharp.json` file (`example.omnisharp.json`) which can be placed at `~/.omnisharp/omnisharp.json` or in your project's tree for a consistent coding style.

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

The capsule grows and shrinks only from the move rules.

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

### Play and replay in Unity

Publish the GameEngine DLL (see below), then open `{clone-root}/Project` in Unity 6.3 LTS and open `Assets/Scenes/CapsuleScene.unity`. Press Play.

- **How to play** is shown under the board during live play and hidden during a replay: move the blue capsule onto the orange food to grow. Reach size 5 to win. Every 6 moves without eating, you shrink. Shrink to nothing and you lose. Bumping into the edge does not count as a move.
- Move with the arrow keys, WASD, or the on-screen Up, Left, Down and Right buttons. A move off the board nudges the capsule and shows a short message; nothing changes.
- The panel shows the size, the moves left before the capsule shrinks, and the moves played. Winning and losing show a clear message.
- **New Game** starts a fresh match on a new engine.
- **Replay** is available once at least one move has been played, during or after a game. It returns to the opening board and walks through the same moves with the same food. A purple banner and background make it clear you are watching a replay, and live input is ignored. The banner reads "REPLAY - playing" while it plays, "REPLAY - paused" when stopped before the end, and "REPLAY - finished" once the last move has been reached and its glide has ended.
- The transport bar has Play/Pause, Step Back, Step Forward, a Speed button (1x, 2x, 0.5x), a scrubber for jumping to any move, "Move N of M" with a short description of the step, and **Exit Replay**, which returns to the live game exactly as it was. Space plays or pauses, Left and Right step, and Escape exits.
- **Copy Game State** copies the recording JSON to the clipboard. **Paste Replay** plays back a recording JSON from the clipboard.
- If a replay step fails, the message is shown and the replay stays on the last good step.

The scene builds its board and UI in code, so there are no prefabs or image files to keep in sync. `PlaybackClock` handles play/pause and speed and knows nothing about the capsule; `BoardView` only draws. All replay positions come from `GameReplayer`.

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
