using System.Text;
using com.heynow.games;

Console.OutputEncoding = Encoding.UTF8;
Console.ResetColor();

Console.BackgroundColor = ConsoleColor.DarkBlue;
Console.WriteLine("╒═══════════════════════════════════════════════════╕");
Console.WriteLine("│ Capsule: eat food, grow to 5, don't shrink away   │");
Console.WriteLine("╘═══════════════════════════════════════════════════╛");
Console.ResetColor();
Console.WriteLine();
Console.WriteLine("Start every new match with a new engine instance, never a reused one.");
Console.WriteLine("Type 'help' for commands. Type 'exit' or Ctrl-C to exit.");
Console.WriteLine();

new Runtime();

class Runtime {
    GameEngine game = new GameEngine();
    GameReplayer? replayer;

    public Runtime() {
        PrintBoard(game.GetState(), game.Seed, "Live match");
        while (true) {
            Console.ForegroundColor = ConsoleColor.DarkGreen;
            Console.Write(replayer == null ? "Capsule> " : "Replay> ");
            Console.ResetColor();
            var input = Console.ReadLine();
            if (input == null) {
                break;
            }
            input = input.Trim();
            if (input.Length == 0) {
                continue;
            }
            if (input.Equals("exit", StringComparison.OrdinalIgnoreCase)
                || input.Equals("quit", StringComparison.OrdinalIgnoreCase)) {
                Console.WriteLine("Have a great day.");
                break;
            }
            try {
                Handle(input);
            } catch (Exception ex) {
                Console.ForegroundColor = ConsoleColor.Red;
                Console.WriteLine(ex.Message);
                Console.ResetColor();
            }
        }
    }

    void Handle(string input) {
        var parts = input.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
        var cmd = parts[0].ToLowerInvariant();

        if (replayer != null && HandleReplay(cmd, parts)) {
            return;
        }

        if (GameEngine.TryParseDirection(cmd, out var direction) && parts.Length == 1) {
            var result = game.Move(direction);
            Console.WriteLine(result.Describe());
            PrintBoard(game.GetState(), game.Seed, "Live match");
            return;
        }

        switch (cmd) {
            case "help":
                PrintHelp();
                break;
            case "board":
                PrintBoard(game.GetState(), game.Seed, "Live match");
                break;
            case "new":
                StartNewMatch(parts);
                break;
            case "save":
                SaveRecording(parts.Length > 1 ? parts[1] : "capsule.replay.json");
                break;
            case "replay":
                if (parts.Length < 2) {
                    Console.WriteLine("Usage: replay <file>");
                    break;
                }
                LoadReplay(parts[1], playThrough: true);
                break;
            case "load":
                if (parts.Length < 2) {
                    Console.WriteLine("Usage: load <file>");
                    break;
                }
                LoadReplay(parts[1], playThrough: false);
                break;
            default:
                Console.WriteLine("Unknown command. Type 'help'.");
                break;
        }
    }

    bool HandleReplay(string cmd, string[] parts) {
        if (replayer == null) {
            return false;
        }
        switch (cmd) {
            case "help":
                PrintHelp();
                return true;
            case "step":
            case "forward":
                if (replayer.IsComplete) {
                    Console.WriteLine("Already at the last step.");
                } else {
                    var step = replayer.StepForward();
                    PrintReplayStep(step);
                }
                return true;
            case "back":
                if (replayer.CurrentStep == 0) {
                    Console.WriteLine("Already at the opening board.");
                } else {
                    PrintReplayStep(replayer.StepBack());
                }
                return true;
            case "goto":
                if (parts.Length < 2 || !int.TryParse(parts[1], out int target)) {
                    Console.WriteLine("Usage: goto <step>");
                    return true;
                }
                PrintReplayStep(replayer.StepTo(target));
                return true;
            case "play":
                while (!replayer.IsComplete) {
                    PrintReplayStep(replayer.StepForward());
                }
                return true;
            case "board":
                PrintReplayStep(replayer.CurrentStepInfo);
                return true;
            case "live":
                replayer = null;
                Console.WriteLine("Back to the live match. Use 'new' for a fresh engine.");
                PrintBoard(game.GetState(), game.Seed, "Live match");
                return true;
            case "new":
                replayer = null;
                StartNewMatch(parts);
                return true;
            case "save":
            case "replay":
            case "load":
                return false;
            default:
                if (GameEngine.TryParseDirection(cmd, out _)) {
                    Console.WriteLine("Replay is loaded. Use step/back/goto/play, or 'live' to return.");
                    return true;
                }
                return false;
        }
    }

    void StartNewMatch(string[] parts) {
        int? seed = null;
        if (parts.Length > 1) {
            if (!int.TryParse(parts[1], out int parsed)) {
                Console.WriteLine("Usage: new [seed]");
                return;
            }
            seed = parsed;
        }
        game = seed.HasValue ? new GameEngine(seed.Value) : new GameEngine();
        replayer = null;
        Console.WriteLine($"New match with seed {game.Seed}.");
        PrintBoard(game.GetState(), game.Seed, "Live match");
    }

    void SaveRecording(string path) {
        var recording = game.GetRecording();
        File.WriteAllText(path, recording.ToJson());
        Console.WriteLine($"Saved {recording.Moves.Count} moves to {Path.GetFullPath(path)}");
    }

    void LoadReplay(string path, bool playThrough) {
        var json = File.ReadAllText(path);
        replayer = GameReplayer.FromJson(json);
        Console.WriteLine($"Loaded replay seed {replayer.Recording.Seed}, {replayer.TotalSteps} steps.");
        if (replayer.EngineVersionMismatch) {
            Console.WriteLine($"Engine version mismatch: recording {replayer.RecordedEngineVersion}, current {GameEngine.Version}.");
        }
        PrintReplayStep(replayer.CurrentStepInfo);
        if (playThrough) {
            while (!replayer.IsComplete) {
                PrintReplayStep(replayer.StepForward());
            }
            Console.WriteLine("Replay finished. Type 'live' to return, or step/back/goto to inspect.");
        } else {
            Console.WriteLine("Replay loaded. Commands: step, back, goto <n>, play, live.");
        }
    }

    void PrintReplayStep(ReplayStepResult step) {
        Console.WriteLine($"Step {replayer!.CurrentStep}/{replayer.TotalSteps}: {step.Describe()}");
        PrintBoard(step.State, replayer.Recording.Seed, "Replay");
    }

    static void PrintHelp() {
        Console.WriteLine("Live match:");
        Console.WriteLine("  n/s/e/w or north/south/east/west  move one square");
        Console.WriteLine("  new [seed]                         start a new match on a new engine");
        Console.WriteLine("  board                              redraw the board");
        Console.WriteLine("  save [file]                        write the recording JSON (default capsule.replay.json)");
        Console.WriteLine("  replay <file>                      load a recording and play it through");
        Console.WriteLine("  load <file>                        load a recording for stepwise replay");
        Console.WriteLine("Replay:");
        Console.WriteLine("  step / back / goto <n> / play / board / live");
        Console.WriteLine("  exit");
        Console.WriteLine();
        Console.WriteLine($"Rules: {GameEngine.BoardSize}x{GameEngine.BoardSize} board, start at ({GameEngine.StartX},{GameEngine.StartY}) size {GameEngine.StartSize}.");
        Console.WriteLine($"Eat food to grow. After {GameEngine.ShrinkEveryMoves} moves without food, shrink by 1.");
        Console.WriteLine($"Win at size {GameEngine.WinSize}. Lose if size shrinks to 0. Moves are orthogonal only.");
        Console.WriteLine("Rejected moves (off the board, or after the game is over) leave state unchanged.");
    }

    static void PrintBoard(GameEngine.State state, int seed, string label) {
        Console.WriteLine($"{label}  seed {seed}  size {state.size}  hunger {state.movesWithoutFood}/{GameEngine.ShrinkEveryMoves}  moves {state.moveCount}  {state.status}");
        Console.Write("   ");
        for (int x = 0; x < GameEngine.BoardSize; x++) {
            Console.Write($" {x}");
        }
        Console.WriteLine();
        for (int y = 0; y < GameEngine.BoardSize; y++) {
            Console.Write($" {y} ");
            for (int x = 0; x < GameEngine.BoardSize; x++) {
                char cell = '.';
                if (x == state.foodX && y == state.foodY && state.status != GameEngine.Status.Won) {
                    cell = 'F';
                }
                if (x == state.x && y == state.y) {
                    cell = 'C';
                }
                Console.Write($" {cell}");
            }
            Console.WriteLine();
        }
        Console.WriteLine();
    }
}
