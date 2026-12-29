# Building a Turn-Based Game with unity-project-template

This guide walks through turning `unity-project-template` into your own turn-based game — from renaming the starter project, to modeling rules in the pure C# engine, to testing, rendering in Unity 6.3 LTS (URP), and shipping a WebGL build.

---

## 1. Who This Guide Is For & Prerequisites

This template is designed for developers building **deterministic, turn-based games** (board games, tactics, card games, puzzles, strategy) who want game rules completely decoupled from Unity.

**Prerequisites:**
- **Unity 6.3 LTS** (`6000.3.30f1`) with the **WebGL Build Support** module installed if you plan to export for browsers.
- **.NET 10 SDK** (pinned via `global.json` at the repo root).
- **Git** and a shell (`bash`/`zsh` on macOS/Linux, or Git Bash / WSL on Windows) for the helper scripts.

Verify your .NET toolchain from the repository root:

```bash
dotnet build unity-project-template.sln
dotnet test unity-project-template.sln --no-build
```

Both commands should finish with **0 warnings and 0 errors**.

---

## 2. Creating Your Project from the Template

After cloning or creating a repository from this template, personalize it before writing game rules:

1. **Product, company, and version:** Open `Project/ProjectSettings/ProjectSettings.asset` (or **Edit > Project Settings > Player** in Unity) and update:
   - `companyName` and `productName` (these populate the WebGL page title and footer via `{{{ PRODUCT_NAME }}}`).
   - `bundleVersion` (e.g. `0.1.0`) — shown in-game via `Application.version` and on the WebGL page via `{{{ PRODUCT_VERSION }}}`.
   - Application/Bundle Identifier under Player Settings for desktop or mobile targets.
2. **Namespaces:**
   - The pure engine under `GameEngine/src/` uses `com.heynow.games`.
   - The Unity scripts under `Project/Assets/_Project/Scripts/` use `com.heynow.project` (and `com.heynow.project.Editor` under `Editor/`).
   - Update these namespaces and the `rootNamespace` fields in the `.asmdef` files (`Project.Runtime.asmdef`, `Project.Editor.asmdef`, `Project.EditModeTests.asmdef`, `Project.PlayModeTests.asmdef`) to match your studio or game.
3. **Engine version:** Update `GameEngine.Version` in `GameEngine/src/GameEngine.cs` whenever your rules change in a way that invalidates older recordings.

---

## 3. Architecture: Pure C# Engine vs. Unity Layer

The repository is intentionally split at the assembly boundary:

```text
GameEngine/src/          netstandard2.1 class library (pure C#, zero Unity references)
GameEngine/test/         net10.0 xUnit unit tests for rules, RNG, and replay
Console/                 net10.0 headless CLI front end for GameEngine
WebBuildServer/          net10.0 local static file server for WebGL builds
Project/                 Unity 6.3 LTS project (URP, Input System, TMP, Tests)
  Assets/_Project/
    Plugins/             (gitignored) published GameEngine.dll + dependencies
    Scripts/             Unity MonoBehaviours, views, input, and UI helpers
    Editor/              WebGL build tools and texture import defaults
    Settings/            URP pipeline asset, renderer, and default Volume profile
    Tests/               EditMode and PlayMode Unity tests
```

**Why keep rules outside Unity?**
- **Instant feedback:** `dotnet test` runs the entire rules suite in milliseconds without launching the Unity Editor.
- **Headless front ends:** `Console/` proves the engine has no hidden Unity dependencies and lets you script playtests or AI matches from the terminal.
- **Strict determinism:** No `UnityEngine.Random`, no frame-rate-dependent `Time.deltaTime`, and no scene-object state leaking into rules.
- **Strict static analysis:** `Directory.Build.props` enables `Nullable`, `AnalysisLevel=latest-recommended`, `EnforceCodeStyleInBuild`, and `TreatWarningsAsErrors` on all .NET projects while explicitly excluding `Project/`.

To publish the compiled engine DLL into Unity:

```bash
dotnet publish GameEngine/src/GameEngine.csproj -c Debug -o Project/Assets/_Project/Plugins
```

Use `-c Release` for release and WebGL builds (which `scripts/build-webgl.sh` does automatically).

---

## 4. Modeling a Turn-Based Game in the Engine

In `GameEngine/src/GameEngine.cs`, each `new GameEngine()` owns a private Redux-style `DataStore<State>` from `com.csutil.cscore`. Outside code cannot mutate state directly — every change goes through a single public entry point (`Move(...)`), which validates the move, dispatches a private action to a pure reducer, updates the state hash, and appends the accepted move to the recording.

To adapt this pattern for a two-player turn-based game (for example, a 3x3 Tic-Tac-Toe game), model five pieces:

1. **Immutable `State`:** Holds the board, whose turn it is, move count, game status (`Playing`, `Won`, `Draw`), winner, and RNG state if your game uses randomness.
2. **Moves as plain data:** A small struct or record describing the player's intent (e.g. `CellMove(int Row, int Col)`).
3. **Legal-move validation:** Reject out-of-bounds, occupied-square, wrong-turn, or post-game moves with a human-readable `RejectReason` without mutating state.
4. **Pure reducer:** Returns a new `State` with the move applied, win/draw checked, and active player flipped.
5. **Seeded RNG (`GameRng`):** If your game draws cards, rolls dice, or spawns items, use the template's `GameRng` (SplitMix64) and store `rngState` inside `State` — never call `System.Random`.

Here is how a minimal Tic-Tac-Toe engine follows the template's exact pattern:

```csharp
public enum Player { X = 1, O = 2 }
public enum MatchStatus { Playing, Won, Draw }

public sealed class TicTacToeState {
    public readonly int[] cells;      // 0 = empty, 1 = X, 2 = O
    public readonly Player currentTurn;
    public readonly MatchStatus status;
    public readonly Player? winner;
    public readonly int moveCount;

    public TicTacToeState(int[] cells, Player currentTurn, MatchStatus status, Player? winner, int moveCount) {
        this.cells = cells;
        this.currentTurn = currentTurn;
        this.status = status;
        this.winner = winner;
        this.moveCount = moveCount;
    }
}

public sealed class TicTacToeEngine {
    // Same private store pattern as GameEngine.cs:
    // validate -> reject or dispatch -> record accepted move + state hash.
    public MoveOutcome Play(int cellIndex) {
        var state = GetState();
        if (state.status != MatchStatus.Playing)
            return MoveOutcome.Rejected("Match is already over.");
        if (cellIndex < 0 || cellIndex >= 9 || state.cells[cellIndex] != 0)
            return MoveOutcome.Rejected("Square is not available.");

        store.Dispatch(new Actions.PlaceMark { CellIndex = cellIndex });
        var next = GetState();
        // Record accepted move and its FNV-1a state hash for replay verification.
        return MoveOutcome.Accepted(next);
    }
}
```

**Rule of thumb:** Always construct a fresh engine instance per match (`new GameEngine()` or `new GameEngine(seed)`). Never reuse an old instance across matches.

---

## 5. Recording and Replay

Every `GameEngine` instance starts recording in its constructor from the opening state. `GetRecording()` returns a `GameRecording` that serializes to plain JSON via `ToJson()` / `GameRecording.FromJson(json)`.

Each recording stores:
- `formatVersion` and `engineVersion`
- `seed` (the initial `GameRng` seed)
- `initialStateHash` (FNV-1a hash of the opening state)
- `moves` (each accepted move plus its post-move `stateHash` checkpoint)
- `finalStateHash`

`GameReplayer` replays any `GameRecording` through a fresh `GameEngine(recording.Seed)`:
- `StepForward()` advances one move and verifies the resulting `stateHash`.
- `StepBack()` and `StepTo(int step)` rebuild cleanly from the seed to reach any earlier step.
- `CurrentStepInfo` describes what happened on that step for HUDs and logs.
- If a rules change causes a hash mismatch, `GameReplayer` throws `ReplayException` naming the exact step and stays on the last valid state.

**Why this is debugging gold:** When a player or playtester hits a bug, they can click **Copy Game State** (or save a `.replay.json` in the console). You paste that JSON into a unit test or click **Paste Replay** in Unity and scrub directly to the failing turn.

---

## 6. Unit Testing Rules & Using the Console App

Write xUnit tests in `GameEngine/test/` for every rule, edge case, and regression:

```bash
dotnet test unity-project-template.sln
```

Good test categories for turn-based games:
- **Rule invariants:** Illegal moves are rejected and leave `ComputeStateHash(state)` unchanged.
- **Seeded determinism:** Two `new GameEngine(42)` instances given the same move sequence produce identical state hashes at every step.
- **Replay round-trips:** `GameRecording.FromJson(engine.GetRecording().ToJson())` replays to the exact `finalStateHash`.
- **Regression fixtures:** Save interesting or bug-triggering recordings as JSON and assert they replay cleanly.

Use `Console/` for fast, headless playtesting without opening Unity:

```bash
cd Console
dotnet run
```

As your game grows, you can add a command to `Console/Program.cs` that pits two bots against each other for 1,000 seeded games to verify no rule throws an exception, no match deadlocks, and win rates stay balanced.

---

## 7. The Unity Side: Bridge, Input, UI, and Animation

Keep Unity scripts thin and focused on presentation:

- **MonoBehaviour bridge (`CapsuleGameMB.cs`):** Owns the live `GameEngine` instance, translates player input into engine calls, and passes the resulting `GameEngine.State` to the view. Never duplicate rule logic in MonoBehaviours.
- **Pure view (`BoardView.cs`):** Renders state and plays visual animations (glides, nudges). Visuals react to state transitions; they never decide whether a move is legal.
- **Step clock (`PlaybackClock.cs`):** Drives replay play/pause and speed (`0.5x`, `1x`, `2x`) independently of game rules.
- **Input System (`ProjectInput.cs`):** The project uses `com.unity.inputsystem` (`activeInputHandler: 1`) and `InputSystemUIInputModule` on the scene's `EventSystem`. Call `ProjectInput.WasKeyPressedThisFrame(Key.Space)`, `ProjectInput.TryGetPointerPosition(out pos)`, etc. instead of legacy `UnityEngine.Input`.
- **TextMeshPro UI (`UiTextFactory.cs`):** Create runtime labels with `UiTextFactory.CreateText(...)`, which defaults to `TextOverflowModes.Truncate`. Avoid `TextOverflowModes.Ellipsis` — LiberationSans SDF has no dedicated bold typeface and emits missing-ellipsis Console warnings on bold text.
- **Version display:** `CapsuleGameMB` renders `"v" + Application.version` in the UI so testers always know which build they are running.

---

## 8. Unity Tests: EditMode, PlayMode, and Test Seams

The template includes two Unity Test Framework assemblies under `Project/Assets/_Project/Tests/`:

- **EditMode (`Project.EditModeTests.asmdef`):** Fast, editor-only tests for Unity-adjacent pure classes such as `PlaybackClockEditModeTests.cs`.
- **PlayMode (`Project.PlayModeTests.asmdef`):** Batchmode-safe scene smoke tests such as `CapsuleScenePlayModeTests.cs`, which loads `CapsuleScene`, fails on any unexpected `LogType.Warning` or `LogType.Error`, exercises live moves and replay, and verifies all TMP labels avoid `Ellipsis`.

**Test-seam and static-reset pattern:**
When a MonoBehaviour needs deterministic behavior in a PlayMode test, expose a narrow static seam and a matching reset method (see `CapsuleGameMB.ForceSeedForTesting` and `CapsuleGameMB.ResetTestState()`):

```csharp
[SetUp]
public void SetUp() {
    CapsuleGameMB.ResetTestState();
}

[TearDown]
public void TearDown() {
    CapsuleGameMB.ResetTestState();
}
```

Always reset static seams in `[TearDown]` so one test never leaks state into the next.

**Running Unity tests from the command line:**

```bash
/Applications/Unity/Hub/Editor/6000.3.30f1/Unity.app/Contents/MacOS/Unity   -batchmode -nographics -projectPath Project   -runTests -testPlatform PlayMode   -testResults /tmp/playmode-results.xml -logFile /tmp/playmode.log
```

Replace `PlayMode` with `EditMode` to run EditMode tests. **If the Unity Editor is already open on `Project/`**, Unity will refuse to open the same project folder in batchmode — run batchmode against a separate clone or temporary copy of the repository instead.

---

## 9. Visual and Performance Defaults (URP)

The template is preconfigured for **Universal Render Pipeline (URP 17.3.0)** with clean, mobile- and WebGL-friendly defaults:

- **Color Space:** Linear (`ProjectSettings.asset`).
- **Pipeline & Renderer:** `Project/Assets/_Project/Settings/TemplateURPAsset.asset` and `TemplateURPRenderer.asset` with **4x MSAA**, HDR enabled, single main-light shadows, no extra shadow-casting lights, and no SSAO/SSR.
- **Post-Processing:** `Project/Assets/_Project/Settings/DefaultVolumeProfile.asset` enables **Neutral tonemapping** with no heavy bloom. The Main Camera has `UniversalAdditionalCameraData` with post-processing on and **FXAA off** (relying on 4x MSAA for crisp edges).
- **Texture Import Defaults:** `Project/Assets/_Project/Editor/TextureImportDefaults.cs` automatically sets `FilterMode.Trilinear` and `anisoLevel = 8` on newly imported textures without overriding textures that already have a `.meta` file.

**Tips for WebGL & mobile:**
- Keep materials on `Universal Render Pipeline/Lit` or `Simple Lit` (and `Sprites/Default` for 2D sprites).
- Avoid adding real-time shadow-casting point/spot lights or screen-space effects (SSAO, SSR) unless you profile them in a real mobile browser.

---

## 10. Building and Shipping WebGL

You can build WebGL either inside the Unity Editor (**Tools > WebGL > Build Only** or **Build and Run (Localhost)**) or headlessly from the terminal:

```bash
./scripts/build-webgl.sh
```

What the build pipeline configures automatically (via `WebBuildTools.cs` and `ProjectSettings.asset`):
- Publishes `GameEngine.dll` (`Release`) into `Project/Assets/_Project/Plugins`.
- Outputs to `Project/WebBuild/` (gitignored).
- Uses **Gzip compression**, **Decompression Fallback**, and **hashed filenames** (`nameFilesAsHashes = true`) so browsers never serve stale cached `.wasm` or `.data` files after a deploy.
- Uses the unbranded responsive template at `Project/Assets/WebGLTemplates/Template/index.html` (loading bar, error banner, fullscreen button, and `{{{ PRODUCT_VERSION }}}`).
- Exits nonzero in batchmode if the build fails or if `-buildTarget WebGL` is omitted.

**Testing locally with `WebBuildServer`:**

```bash
dotnet run --project WebBuildServer -- --port 8080 --webbuild Project/WebBuild
```

Open `http://127.0.0.1:8080/`. `WebBuildServer` sniffs gzip magic bytes (`0x1F 0x8B`) on `*.unityweb` files and serves them with `Content-Encoding: gzip` and the true inner `Content-Type` (`application/wasm`, `application/javascript`, `application/json`, or `application/octet-stream`).

**Static hosting notes:** When deploying `Project/WebBuild/` to a CDN or web host (Nginx, S3/CloudFront, Cloudflare Pages, Netlify), configure your host to send `Content-Encoding: gzip` and the matching `Content-Type` for `*.wasm.unityweb`, `*.framework.js.unityweb`, and `*.data.unityweb`. Because Decompression Fallback is enabled, the build will still boot on hosts without custom headers, at the cost of slower client-side JS decompression.

---

## 11. Release Workflow

The template uses fragment-based changelogs so parallel pull requests never conflict on `CHANGELOG.md`:

1. In each feature or fix PR, add one short Markdown file under `changelog.d/` named `<issue-or-PR#>-short-slug.md` (see `changelog.d/README.md`).
2. Before cutting a release, bump `bundleVersion` in `Project/ProjectSettings/ProjectSettings.asset` (e.g. `0.2.0`) — this automatically updates both the in-game version label and the WebGL page footer.
3. Fold all fragments into `CHANGELOG.md`:

```bash
scripts/changelog-fold.sh 0.2.0 "Short summary of the release."
```

4. Commit the updated `CHANGELOG.md`, deleted fragments, and `ProjectSettings.asset`, then build and tag `v0.2.0`.

---

## 12. Next Steps

Once your core turn-based loop is playable, tested, and shipping to WebGL:

- **AI opponents:** Implement a bot (heuristic, minimax, or MCTS) in a separate library or inside `GameEngine/src` that reads `GameEngine.State` and returns a legal move. Benchmark it in `Console/` at thousands of games per minute.
- **Hotseat vs. networked multiplayer:** Hotseat only requires swapping which player's UI is active on each turn. For online multiplayer, run an **authoritative server** (for example, an ASP.NET Core WebSocket service referencing your `GameEngine` project) that owns the canonical `GameEngine` instance, validates every client move, and broadcasts accepted moves to all players.
- **Save / load:** `GameRecording.ToJson()` already gives you a compact, versioned, hash-verified save format — persist it to disk, `PlayerPrefs`, or cloud storage and restore via `GameReplayer`.
- **Accessibility:** Pair color cues with shapes, labels, or icons for colorblind players; test UI legibility at smaller laptop/tablet sizes; and keep full keyboard and pointer/touch parity via `ProjectInput`.
