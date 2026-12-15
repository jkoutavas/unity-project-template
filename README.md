# unity-project-template

_Last updated December 14th, 2026_

A Unity project template for Heynow Games.

I like seperating my game logic from UI. This template represents the current state of my understanding on how to make that separation in a Unity project. Here's what it has:

1. Unity 6.3 LTS (6000.3.30f1) sample project at `{clone-root}/Project` using Lurking-Ninja's approach for laying out the project: "I keep a `_<projectname>` folder, where my stuff lives, outside of this the plugins and assets can go haywire if they want. I don't care." (Ref: [This Unity Forum Post](https://forum.unity.com/threads/mature-project-folder-structure.654694/))
2. A "GameEngine" directory at `{clone-root}/GameEngine/src` separated completely from the Unity Project. This allows independent development and testing of the game's logic. The Unity project integrates with it via a debugable .dll Plugin. The Engine is "pure dotnet", no UI, and `netstandard2.1`. There is no singleton: each `new GameEngine()` owns its own store. Sample-scene scripts reach it through `GameEngineMB`, which creates the engine in `Awake`. Other MonoBehaviours take a serialized `gameEngine` reference, and fall back to `FindFirstObjectByType` when that reference is unset.
3. Using [cs-util-com/cscore](https://github.com/cs-util-com/cscore)'s Redux-like [Immutable Datastore](https://github.com/cs-util-com/cscore#immutable-datastore) to handle model, store, actions, and reducers.
4. xUnit.net based unit testing at `{clone-root}/GameEngine/test` (`net6.0`; `dotnet test` in that directory, or `dotnet test test.sln`). `TestTwoEnginesAreIndependent` grows one engine and checks that the other engine's size does not change.
5. A dotnet console app at `{clone-root}/Console` (`net6.0`) for interaction with the GameEngine, again, separate from Unity. Allowing for an independent "front end" to the GameEngine which validates the GameEngine as purely a backend without Unity dependencies. The Console is using the [Command Line Parser](https://www.nuget.org/packages/CommandLineParser/) nuget package to provide a REPL to interact with the GameEngine. Run it with `dotnet run` from that directory.
6. An example `omnisharp.json` file (`example.omnisharp.json`) which can be placed at `~/.omnisharp/omnisharp.json` or in your project's tree for a consistent coding style.

Have a look at the merged PR descriptions for some further details about these features.


(this needs refinement) To put the GameEngine's .dll into the Unity project (at `{clone-root}/Project`):

```
cd {clone-root}/GameEngine/src
dotnet publish -c Debug -o ../../Project/Assets/_Project/Plugins
```
