using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;
using com.heynow.games;

namespace com.heynow.project {
    /// <summary>
    /// The capsule game scene: builds the board and UI, plays the live game,
    /// and plays recordings back through GameReplayer.
    ///
    /// Live play and replay are separate. The live GameEngine is never touched
    /// while a replay is showing, so leaving the replay shows it exactly as it was.
    /// Replay positions always come from the GameReplayer; this script only draws them.
    /// </summary>
    public class CapsuleGameMB : MonoBehaviour {
        static readonly Color Ink = new Color(0.08f, 0.09f, 0.12f);
        static readonly Color Paper = new Color(0.97f, 0.97f, 0.95f);
        static readonly Color ButtonColor = new Color(0.16f, 0.22f, 0.34f);
        static readonly Color ReplayColor = new Color(0.45f, 0.20f, 0.60f);
        static readonly Color ReplayPaper = new Color(0.95f, 0.91f, 0.98f);
        static readonly Color WinColor = new Color(0.05f, 0.42f, 0.18f);
        static readonly Color LossColor = new Color(0.70f, 0.10f, 0.10f);
        static readonly Color WarnColor = new Color(0.65f, 0.30f, 0.00f);

        const float LiveGlideSeconds = 0.15f;
        const float NoticeSeconds = 1.6f;

        GameEngine live = null!;
        BoardView board = null!;
        readonly PlaybackClock clock = new PlaybackClock();

        // Replay being watched, or null during live play.
        GameReplayer replay;
        string replayError = "";
        bool replayStepPending;   // a replay glide is running; the next step waits for it
        bool scrubbing;

        string liveMessage = "";
        float liveMessageTimer;
        string copiedMessage = "";
        float copiedTimer;

        Camera cam = null!;
        TextMeshProUGUI statusText = null!, messageText = null!, bannerText = null!;
        Image banner = null!;
        Button replayButton = null!, copyButton = null!, newGameButton = null!;
        Button[] directionButtons = null!;
        GameObject transport = null!;
        Button playPauseButton = null!, speedButton = null!;
        TextMeshProUGUI playPauseLabel = null!, speedLabel = null!, moveText = null!, stepText = null!, replayMessageText = null!;
        Slider scrubber = null!;

        /// <summary>
        /// Optional test seam: when set, <see cref="NewGame"/> creates a deterministic
        /// engine with this seed. Always clear via <see cref="ResetTestState"/> in TearDown.
        /// </summary>
        public static int? ForceSeedForTesting { get; set; }

        /// <summary>Resets all static test seams to their production defaults.</summary>
        public static void ResetTestState() {
            ForceSeedForTesting = null;
        }

        public bool IsReplaying => replay != null;
        public GameEngine LiveEngine => live;
        public GameReplayer Replayer => replay;
        public BoardView Board => board;
        public PlaybackClock Clock => clock;
        public string ReplayError => replayError;

        void Start() {
            cam = Camera.main;
            cam.orthographic = true;
            cam.orthographicSize = 4.5f;
            cam.transform.position = new Vector3(0f, 0f, -10f);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Paper;

            board = new BoardView(new Vector3(-3.1f, 0.35f, 0f));
            BuildUi();
            NewGame();
        }

        void Update() {
            float dt = Time.deltaTime;
            if (replay == null) {
                ReadLiveKeys();
            } else {
                ReadReplayKeys();
                TickReplay(dt);
            }
            board.Tick(dt);

            if (liveMessageTimer > 0f) {
                liveMessageTimer -= dt;
                if (liveMessageTimer <= 0f) {
                    liveMessage = "";
                }
            }
            if (copiedTimer > 0f) {
                copiedTimer -= dt;
                if (copiedTimer <= 0f) {
                    copiedMessage = "";
                }
            }
            RefreshUi();
        }

        // ---------- Live game ----------

        public void NewGame() {
            if (replay != null) {
                return;
            }
            live = ForceSeedForTesting.HasValue ? new GameEngine(ForceSeedForTesting.Value) : new GameEngine();
            liveMessage = "";
            board.Show(live.GetState());
        }

        public void MoveNorth() => TryLiveMove(GameEngine.Direction.North);
        public void MoveSouth() => TryLiveMove(GameEngine.Direction.South);
        public void MoveEast() => TryLiveMove(GameEngine.Direction.East);
        public void MoveWest() => TryLiveMove(GameEngine.Direction.West);

        void TryLiveMove(GameEngine.Direction direction) {
            if (replay != null) {
                return;   // live input is ignored while watching a replay
            }
            var result = live.Move(direction);
            if (!result.Accepted) {
                board.Nudge(direction);
                liveMessage = result.RejectReason ?? "That move is not allowed.";
                liveMessageTimer = NoticeSeconds;
                return;
            }
            liveMessage = "";
            board.GlideTo(live.GetState(), LiveGlideSeconds);
        }

        void ReadLiveKeys() {
            if (ProjectInput.WasKeyPressedThisFrame(Key.UpArrow) || ProjectInput.WasKeyPressedThisFrame(Key.W)) MoveNorth();
            if (ProjectInput.WasKeyPressedThisFrame(Key.DownArrow) || ProjectInput.WasKeyPressedThisFrame(Key.S)) MoveSouth();
            if (ProjectInput.WasKeyPressedThisFrame(Key.LeftArrow) || ProjectInput.WasKeyPressedThisFrame(Key.A)) MoveWest();
            if (ProjectInput.WasKeyPressedThisFrame(Key.RightArrow) || ProjectInput.WasKeyPressedThisFrame(Key.D)) MoveEast();
        }

        void ReadReplayKeys() {
            if (ProjectInput.WasKeyPressedThisFrame(Key.Space)) TogglePlay();
            if (ProjectInput.WasKeyPressedThisFrame(Key.LeftArrow)) StepBack();
            if (ProjectInput.WasKeyPressedThisFrame(Key.RightArrow)) StepForward();
            if (ProjectInput.WasKeyPressedThisFrame(Key.Escape)) ExitReplay();
        }

        // ---------- Replay ----------

        /// <summary>Starts watching the live game's recording from the opening board.</summary>
        public void StartReplay() {
            if (replay != null || live.GetState().moveCount == 0) {
                return;
            }
            OpenReplay(live.GetRecording());
        }

        /// <summary>Watches a recording pasted as JSON, e.g. one copied with Copy Game State.</summary>
        public void PasteReplay() {
            if (replay != null) {
                return;
            }
            try {
                OpenReplay(GameRecording.FromJson(GUIUtility.systemCopyBuffer));
            } catch (ReplayException e) {
                liveMessage = "Clipboard is not a recording: " + e.Message;
                liveMessageTimer = NoticeSeconds * 2f;
            }
        }

        void OpenReplay(GameRecording recording) {
            clock.Pause();
            replayError = "";
            replayStepPending = false;
            try {
                replay = new GameReplayer(recording);
            } catch (ReplayException e) {
                // Could not even show the opening board: stay in the live game and say why.
                replay = null;
                liveMessage = "Cannot replay: " + e.Message;
                liveMessageTimer = NoticeSeconds * 2f;
                return;
            }
            board.Show(replay.State);
        }

        public void ExitReplay() {
            if (replay == null) {
                return;
            }
            replay = null;
            clock.Pause();
            replayStepPending = false;
            board.Show(live.GetState());
        }

        public void TogglePlay() {
            if (replay == null) {
                return;
            }
            if (clock.IsPlaying) {
                clock.Pause();
            } else if (!replay.IsComplete && replayError == "") {
                clock.Play();
            }
        }

        public void StepForward() {
            if (replay == null) {
                return;
            }
            clock.Pause();
            clock.RestartStepTimer();
            StepReplayForward(animate: true);
        }

        public void StepBack() {
            if (replay == null || replay.CurrentStep == 0) {
                return;
            }
            clock.Pause();
            TryReplayStep(() => replay.StepBack(), animate: true);
        }

        public void NextSpeed() {
            clock.NextSpeed();
        }

        /// <summary>Scrubber callback: jump straight to a move, ending any glide.</summary>
        public void ScrubTo(int step) {
            if (replay == null || scrubbing) {
                return;
            }
            clock.Pause();
            step = Mathf.Clamp(step, 0, replay.TotalSteps);
            if (step == replay.CurrentStep && !board.IsGliding) {
                return;
            }
            TryReplayStep(() => replay.StepTo(step), animate: false);
        }

        void TickReplay(float dt) {
            if (replayStepPending && !board.IsGliding) {
                replayStepPending = false;
            }
            if (!clock.IsPlaying || replayStepPending) {
                return;
            }
            if (clock.Tick(dt)) {
                StepReplayForward(animate: true);
            }
        }

        void StepReplayForward(bool animate) {
            if (replay == null || replay.IsComplete) {
                clock.Pause();
                return;
            }
            TryReplayStep(() => replay.StepForward(), animate);
            if (replay != null && replay.IsComplete) {
                clock.Pause();
            }
        }

        // Runs one replayer call. On failure the replayer stays on its last good
        // step, so the board is drawn from there and the message is shown.
        void TryReplayStep(System.Action step, bool animate) {
            if (replay == null) {
                return;
            }
            replayError = "";
            try {
                step();
            } catch (ReplayException e) {
                replayError = e.Message;
                clock.Pause();
                animate = false;
            }
            if (animate) {
                board.GlideTo(replay.State, clock.StepSeconds * 0.6f);
                replayStepPending = true;
            } else {
                board.Show(replay.State);
                replayStepPending = false;
            }
        }

        // ---------- Copy ----------

        public void CopyGameState() {
            try {
                var recording = replay != null ? replay.Recording : live.GetRecording();
                GUIUtility.systemCopyBuffer = recording.ToJson();
                copiedMessage = "Copied!";
            } catch (System.Exception e) {
                copiedMessage = e.Message;
            }
            copiedTimer = NoticeSeconds;
        }

        // ---------- UI ----------

        /// <summary>
        /// "REPLAY - playing" while playing, "REPLAY - finished" once the last move
        /// has been reached and its glide has ended, otherwise "REPLAY - paused".
        /// </summary>
        string ReplayBannerText() {
            if (clock.IsPlaying) {
                return "REPLAY - playing";
            }
            bool finalGlideDone = !replayStepPending && !board.IsGliding;
            if (replay!.IsComplete && finalGlideDone) {
                return "REPLAY - finished";
            }
            return "REPLAY - paused";
        }

        static string HowToPlayText() {
            return "How to play: move the blue capsule onto the orange food to grow.\n"
                + $"Reach size {GameEngine.WinSize} to win. Every {GameEngine.ShrinkEveryMoves} moves without eating, you shrink.\n"
                + "Shrink to nothing and you lose. Bumping into the edge does not count as a move.";
        }

        void RefreshUi() {
            bool replaying = replay != null;
            var state = replaying ? replay!.State : live.GetState();

            cam.backgroundColor = replaying ? ReplayPaper : Paper;
            banner.gameObject.SetActive(replaying);
            transport.SetActive(replaying);

            int movesLeft = GameEngine.ShrinkEveryMoves - state.movesWithoutFood;
            statusText.text = $"Size {state.size} of {GameEngine.WinSize}\nMoves before shrink: {movesLeft}\nMoves played: {state.moveCount}";

            if (replaying) {
                bannerText.text = ReplayBannerText();
                moveText.text = $"Move {replay!.CurrentStep} of {replay.TotalSteps}";
                stepText.text = replay.CurrentStepInfo.Describe();
                replayMessageText.text = replayError != "" ? replayError
                    : state.status == GameEngine.Status.Won ? "The capsule won."
                    : state.status == GameEngine.Status.Lost ? "The capsule lost."
                    : "";
                replayMessageText.color = replayError != "" ? LossColor : Ink;
                playPauseLabel.text = clock.IsPlaying ? "Pause" : "Play";
                speedLabel.text = $"Speed {clock.Speed:0.#}x";
                scrubbing = true;
                scrubber.maxValue = replay.TotalSteps;
                scrubber.value = replay.CurrentStep;
                scrubbing = false;
            }

            // Live-only controls are hidden during a replay.
            newGameButton.gameObject.SetActive(!replaying);
            replayButton.gameObject.SetActive(!replaying);
            replayButton.interactable = live.GetState().moveCount > 0;
            foreach (var b in directionButtons) {
                b.gameObject.SetActive(!replaying);
            }
            keysHint.gameObject.SetActive(!replaying);
            howToPlayText.gameObject.SetActive(!replaying);

            if (!replaying) {
                var liveState = live.GetState();
                if (liveState.status == GameEngine.Status.Won) {
                    messageText.text = "You win!\nThe capsule reached size 5.";
                    messageText.color = WinColor;
                } else if (liveState.status == GameEngine.Status.Lost) {
                    messageText.text = "You lose.\nThe capsule shrank away.";
                    messageText.color = LossColor;
                } else {
                    messageText.text = liveMessage;
                    messageText.color = WarnColor;
                }
            } else {
                messageText.text = "";
            }
            if (!replaying) {
                replayMessageText.text = "";
            }
            copyLabel.text = copiedMessage == "" ? "Copy Game State" : copiedMessage;
        }

        TextMeshProUGUI copyLabel = null!, keysHint = null!, howToPlayText = null!;

        void BuildUi() {
            if (FindFirstObjectByType<EventSystem>() == null) {
                new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            }

            var canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceCamera;
            canvas.worldCamera = cam;
            canvas.planeDistance = 1f;
            var scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1440f, 900f);
            scaler.matchWidthOrHeight = 0.5f;
            var root = canvasGo.transform;


            var title = UiTextFactory.CreateText(root, "Title", 52f, Ink, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, "Capsule");
            Place(title.rectTransform, 40f, -20f, 400f, 70f, top: true);

            var versionText = UiTextFactory.CreateText(root, "Version", 20f, new Color(0.35f, 0.38f, 0.44f), TextAlignmentOptions.MidlineLeft, FontStyles.Normal, "v" + Application.version);
            Place(versionText.rectTransform, 250f, -38f, 180f, 36f, top: true);

            banner = MakeImage("Replay banner", root, ReplayColor);
            var bannerRt = banner.rectTransform;
            bannerRt.anchorMin = new Vector2(0f, 1f);
            bannerRt.anchorMax = new Vector2(1f, 1f);
            bannerRt.pivot = new Vector2(0.5f, 1f);
            bannerRt.anchoredPosition = Vector2.zero;
            bannerRt.sizeDelta = new Vector2(0f, 84f);
            bannerText = UiTextFactory.CreateText(banner.transform, "Replay banner text", 46f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, "REPLAY");
            Stretch(bannerText.rectTransform);

            // Right-hand panel.
            statusText = UiTextFactory.CreateText(root, "Status", 34f, Ink, TextAlignmentOptions.TopLeft, FontStyles.Bold, "");
            Place(statusText.rectTransform, 960f, -120f, 450f, 160f, top: true);

            messageText = UiTextFactory.CreateText(root, "Message", 34f, WarnColor, TextAlignmentOptions.TopLeft, FontStyles.Bold, "");
            Place(messageText.rectTransform, 960f, -290f, 450f, 110f, top: true);

            directionButtons = new[] {
                MakeButton("Up", root, "Up", 1060f, -420f, 110f, 90f, MoveNorth, ButtonColor),
                MakeButton("Left", root, "Left", 940f, -520f, 110f, 90f, MoveWest, ButtonColor),
                MakeButton("Down", root, "Down", 1060f, -520f, 110f, 90f, MoveSouth, ButtonColor),
                MakeButton("Right", root, "Right", 1180f, -520f, 110f, 90f, MoveEast, ButtonColor),
            };
            // Short how-to under the board, live play only.
            howToPlayText = UiTextFactory.CreateText(root, "How to play", 28f, Ink, TextAlignmentOptions.TopLeft, FontStyles.Normal, HowToPlayText());
            Place(howToPlayText.rectTransform, 110f, -700f, 820f, 190f, top: true);

            keysHint = UiTextFactory.CreateText(root, "Keys hint", 26f, Ink, TextAlignmentOptions.Center, FontStyles.Normal, "Arrow keys or WASD");
            Place(keysHint.rectTransform, 940f, -615f, 350f, 36f, top: true);

            newGameButton = MakeButton("New Game", root, "New Game", 940f, -670f, 200f, 76f, NewGame, ButtonColor).GetComponent<Button>();
            replayButton = MakeButton("Replay", root, "Replay", 1160f, -670f, 200f, 76f, StartReplay, ReplayColor).GetComponent<Button>();
            copyButton = MakeButton("Copy", root, "Copy Game State", 940f, -760f, 270f, 76f, CopyGameState, ButtonColor).GetComponent<Button>();
            copyLabel = copyButton.GetComponentInChildren<TextMeshProUGUI>();
            MakeButton("Paste", root, "Paste Replay", 1220f, -760f, 190f, 76f, PasteReplay, ReplayColor);

            BuildTransport(root);
        }

        void BuildTransport(Transform root) {
            var bar = MakeImage("Transport bar", root, new Color(0.88f, 0.82f, 0.93f));
            var barRt = bar.rectTransform;
            barRt.anchorMin = new Vector2(0f, 0f);
            barRt.anchorMax = new Vector2(1f, 0f);
            barRt.pivot = new Vector2(0.5f, 0f);
            barRt.anchoredPosition = Vector2.zero;
            barRt.sizeDelta = new Vector2(0f, 200f);
            transport = bar.gameObject;

            playPauseButton = MakeButton("PlayPause", bar.transform, "Play", 30f, 136f, 150f, 72f, TogglePlay, ReplayColor).GetComponent<Button>();
            playPauseLabel = playPauseButton.GetComponentInChildren<TextMeshProUGUI>();
            MakeButton("StepBack", bar.transform, "Step Back", 195f, 136f, 170f, 72f, StepBack, ButtonColor);
            MakeButton("StepForward", bar.transform, "Step Forward", 380f, 136f, 200f, 72f, StepForward, ButtonColor);
            speedButton = MakeButton("Speed", bar.transform, "Speed 1x", 595f, 136f, 180f, 72f, NextSpeed, ButtonColor).GetComponent<Button>();
            speedLabel = speedButton.GetComponentInChildren<TextMeshProUGUI>();
            MakeButton("Exit", bar.transform, "Exit Replay", 1210f, 136f, 200f, 72f, ExitReplay, new Color(0.55f, 0.12f, 0.12f));

            moveText = UiTextFactory.CreateText(bar.transform, "Move counter", 32f, Ink, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, "");
            PlaceBottomLeft(moveText.rectTransform, 795f, 124f, 400f, 44f);
            stepText = UiTextFactory.CreateText(bar.transform, "Step description", 28f, Ink, TextAlignmentOptions.MidlineLeft, FontStyles.Normal, "");
            PlaceBottomLeft(stepText.rectTransform, 795f, 82f, 410f, 40f);

            scrubber = MakeSlider(bar.transform, 30f, 22f, 1380f, 34f);
            scrubber.onValueChanged.AddListener(v => ScrubTo(Mathf.RoundToInt(v)));

            replayMessageText = UiTextFactory.CreateText(root, "Replay message", 30f, Ink, TextAlignmentOptions.MidlineLeft, FontStyles.Bold, "");
            PlaceBottomLeft(replayMessageText.rectTransform, 960f, 300f, 450f, 120f);
        }

        // ---------- UI helpers ----------

        Image MakeImage(string name, Transform parent, Color color) {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        Button MakeButton(string name, Transform parent, string label, float x, float y, float w, float h, UnityEngine.Events.UnityAction onClick, Color color) {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var button = go.GetComponent<Button>();
            button.onClick.AddListener(onClick);
            var colors = button.colors;
            colors.disabledColor = new Color(0.6f, 0.6f, 0.6f, 0.6f);
            button.colors = colors;
            // Buttons are placed from the top-left, except inside the bottom transport bar.
            if (parent.name == "Transport bar") {
                PlaceBottomLeft(go.GetComponent<RectTransform>(), x, y - 36f, w, h);
            } else {
                Place(go.GetComponent<RectTransform>(), x, y, w, h, top: true);
            }
            var text = UiTextFactory.CreateText(go.transform, "Label", 30f, Color.white, TextAlignmentOptions.Center, FontStyles.Bold, label);
            Stretch(text.rectTransform);
            return button;
        }

        Slider MakeSlider(Transform parent, float x, float y, float w, float h) {
            var go = new GameObject("Scrubber", typeof(RectTransform), typeof(Slider));
            go.transform.SetParent(parent, false);
            PlaceBottomLeft(go.GetComponent<RectTransform>(), x, y, w, h);
            var slider = go.GetComponent<Slider>();

            var back = MakeImage("Background", go.transform, new Color(0.55f, 0.50f, 0.60f));
            back.raycastTarget = true;
            Stretch(back.rectTransform);

            var fillArea = new GameObject("Fill Area", typeof(RectTransform)).GetComponent<RectTransform>();
            fillArea.SetParent(go.transform, false);
            Stretch(fillArea);
            var fill = MakeImage("Fill", fillArea, ReplayColor);
            Stretch(fill.rectTransform);

            var handleArea = new GameObject("Handle Slide Area", typeof(RectTransform)).GetComponent<RectTransform>();
            handleArea.SetParent(go.transform, false);
            Stretch(handleArea);
            var handle = MakeImage("Handle", handleArea, new Color(0.10f, 0.10f, 0.12f));
            handle.raycastTarget = true;
            handle.rectTransform.sizeDelta = new Vector2(36f, 18f);

            slider.fillRect = fill.rectTransform;
            slider.handleRect = handle.rectTransform;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = true;
            return slider;
        }

        static void Stretch(RectTransform rt) {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        // x from the left edge; y is negative downward from the top when top is true.
        static void Place(RectTransform rt, float x, float y, float w, float h, bool top) {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 1f);
            rt.pivot = new Vector2(0f, 1f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }

        static void PlaceBottomLeft(RectTransform rt, float x, float y, float w, float h) {
            rt.anchorMin = rt.anchorMax = new Vector2(0f, 0f);
            rt.pivot = new Vector2(0f, 0f);
            rt.anchoredPosition = new Vector2(x, y);
            rt.sizeDelta = new Vector2(w, h);
        }
    }
}

