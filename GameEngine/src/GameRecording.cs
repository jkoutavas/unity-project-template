#nullable enable

using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace com.heynow.games {
    public sealed class RecordedMove {
        public string Direction { get; set; } = "";
        public string StateHash { get; set; } = "";
    }

    /// <summary>
    /// Versioned, readable JSON recording of one capsule match: seed plus the
    /// player's accepted moves and a state hash after each move.
    /// Uses explicit JObject/JArray serialization (zero reflection) for Unity
    /// WebGL/IL2CPP safety.
    /// </summary>
    public sealed class GameRecording {
        public const int CurrentFormatVersion = 1;

        public int FormatVersion { get; set; } = CurrentFormatVersion;
        public string EngineVersion { get; set; } = GameEngine.Version;
        public string? CreatedAtUtc { get; set; }
        public string RngAlgorithm { get; set; } = GameRng.AlgorithmName;
        public int Seed { get; set; }
        public int BoardColumns { get; set; } = GameEngine.BoardSize;
        public int BoardRows { get; set; } = GameEngine.BoardSize;
        public string InitialStateHash { get; set; } = "";
        public List<RecordedMove> Moves { get; set; } = new List<RecordedMove>();
        public string FinalStateHash { get; set; } = "";

        public string ToJson(bool indented = true) {
            return ToJObject().ToString(indented ? Formatting.Indented : Formatting.None);
        }

        public JObject ToJObject() {
            var root = new JObject {
                ["formatVersion"] = FormatVersion,
                ["engineVersion"] = EngineVersion,
            };
            if (!string.IsNullOrEmpty(CreatedAtUtc)) {
                root["createdAtUtc"] = CreatedAtUtc;
            }
            root["rngAlgorithm"] = RngAlgorithm;
            root["seed"] = Seed;
            root["board"] = new JObject {
                ["columns"] = BoardColumns,
                ["rows"] = BoardRows,
            };
            if (!string.IsNullOrEmpty(InitialStateHash)) {
                root["initialStateHash"] = InitialStateHash;
            }

            var movesArr = new JArray();
            for (int i = 0; i < Moves.Count; i++) {
                var moveObj = new JObject {
                    ["direction"] = Moves[i].Direction,
                    ["stateHash"] = Moves[i].StateHash,
                };
                movesArr.Add(moveObj);
            }
            root["moves"] = movesArr;

            if (!string.IsNullOrEmpty(FinalStateHash)) {
                root["finalStateHash"] = FinalStateHash;
            }
            return root;
        }

        public static GameRecording FromJson(string json) {
            if (string.IsNullOrWhiteSpace(json)) {
                throw new ReplayFormatException("Recording JSON is empty.");
            }
            JObject root;
            try {
                root = JObject.Parse(json);
            } catch (JsonException ex) {
                throw new ReplayFormatException($"Malformed recording JSON: {ex.Message}", ex);
            }
            try {
                return FromJObject(root);
            } catch (FormatException ex) {
                throw new ReplayFormatException(ex.Message, ex);
            }
        }

        public static GameRecording FromJObject(JObject root) {
            if (root == null) {
                throw new ArgumentNullException(nameof(root));
            }

            int formatVersion = RequireInt(root, "formatVersion");
            if (formatVersion != CurrentFormatVersion) {
                throw new ReplayFormatException(
                    $"Unsupported recording formatVersion {formatVersion} (expected {CurrentFormatVersion}).");
            }

            var rec = new GameRecording {
                FormatVersion = formatVersion,
                EngineVersion = RequireString(root, "engineVersion"),
                RngAlgorithm = RequireString(root, "rngAlgorithm"),
                Seed = RequireInt(root, "seed"),
            };

            if (rec.RngAlgorithm != GameRng.AlgorithmName) {
                throw new ReplayFormatException(
                    $"Unsupported RNG algorithm '{rec.RngAlgorithm}' (expected '{GameRng.AlgorithmName}').");
            }

            if (root.TryGetValue("createdAtUtc", out var createdTok) && createdTok.Type == JTokenType.String) {
                rec.CreatedAtUtc = createdTok.Value<string>();
            }

            var boardObj = RequireObject(root, "board");
            rec.BoardColumns = RequireInt(boardObj, "columns");
            rec.BoardRows = RequireInt(boardObj, "rows");

            rec.InitialStateHash = RequireString(root, "initialStateHash");
            if (string.IsNullOrEmpty(rec.InitialStateHash)) {
                throw new ReplayFormatException("Recording initialStateHash is empty.");
            }

            var movesArr = RequireArray(root, "moves");
            for (int i = 0; i < movesArr.Count; i++) {
                var moveObj = AsObject(movesArr[i], $"moves[{i}]");
                string stateHash = RequireString(moveObj, "stateHash");
                if (string.IsNullOrEmpty(stateHash)) {
                    throw new ReplayFormatException($"Recording moves[{i}].stateHash is empty.");
                }
                rec.Moves.Add(new RecordedMove {
                    Direction = RequireString(moveObj, "direction"),
                    StateHash = stateHash,
                });
            }

            rec.FinalStateHash = RequireString(root, "finalStateHash");
            if (string.IsNullOrEmpty(rec.FinalStateHash)) {
                throw new ReplayFormatException("Recording finalStateHash is empty.");
            }

            return rec;
        }

        internal static int RequireInt(JObject obj, string name) {
            if (!obj.TryGetValue(name, out var tok) || tok.Type != JTokenType.Integer) {
                throw new FormatException($"Missing or invalid integer '{name}'.");
            }
            return tok.Value<int>();
        }

        internal static string RequireString(JObject obj, string name) {
            if (!obj.TryGetValue(name, out var tok) || tok.Type != JTokenType.String) {
                throw new FormatException($"Missing or invalid string '{name}'.");
            }
            return tok.Value<string>() ?? "";
        }

        internal static JObject RequireObject(JObject obj, string name) {
            if (!obj.TryGetValue(name, out var tok) || !(tok is JObject child)) {
                throw new FormatException($"Missing or invalid object '{name}'.");
            }
            return child;
        }

        internal static JArray RequireArray(JObject obj, string name) {
            if (!obj.TryGetValue(name, out var tok) || !(tok is JArray arr)) {
                throw new FormatException($"Missing or invalid array '{name}'.");
            }
            return arr;
        }

        internal static JObject AsObject(JToken tok, string label) {
            if (!(tok is JObject obj)) {
                throw new FormatException($"Expected object at {label}.");
            }
            return obj;
        }
    }
}
