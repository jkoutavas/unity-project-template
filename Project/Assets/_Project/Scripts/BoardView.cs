using UnityEngine;
using com.heynow.games;

namespace com.heynow.project {
    /// <summary>
    /// Draws the 5x5 board, the food and the capsule. It only draws: the game
    /// rules live in GameEngine, and replay positions come from GameReplayer.
    ///
    /// The capsule can glide from one square to the next. Starting a new glide
    /// or calling Show() ends the previous one, so animations never overlap.
    /// </summary>
    public class BoardView {
        public const float CellSize = 1f;

        static readonly Color LightSquare = new Color(0.99f, 0.99f, 0.98f);
        static readonly Color DarkSquare = new Color(0.78f, 0.82f, 0.88f);
        static readonly Color Border = new Color(0.12f, 0.14f, 0.18f);
        static readonly Color CapsuleColor = new Color(0.10f, 0.30f, 0.75f);
        static readonly Color FoodColor = new Color(0.95f, 0.55f, 0.05f);
        static readonly Color FoodOutline = new Color(0.35f, 0.18f, 0.00f);

        readonly Transform root;
        readonly Transform capsule;
        readonly Transform food;
        readonly Sprite squareSprite;
        readonly Sprite circleSprite;

        // Glide in progress.
        bool gliding;
        float glideTime;
        float glideSeconds;
        Vector3 glideFrom;
        Vector3 glideTo;
        float scaleFrom;
        float scaleTo;

        // Short refusal nudge toward a blocked direction.
        float nudgeTime;
        Vector3 nudgeDirection;

        public int CapsuleX { get; private set; }
        public int CapsuleY { get; private set; }
        public int FoodX { get; private set; }
        public int FoodY { get; private set; }
        public int CapsuleSize { get; private set; }
        public bool IsGliding => gliding;

        public BoardView(Vector3 center) {
            root = new GameObject("Board").transform;
            root.position = center;
            squareSprite = MakeSprite(false);
            circleSprite = MakeSprite(true);

            int n = GameEngine.BoardSize;
            var border = MakePiece("Border", squareSprite, Border, -2);
            border.localScale = new Vector3(n * CellSize + 0.16f, n * CellSize + 0.16f, 1f);

            for (int y = 0; y < n; y++) {
                for (int x = 0; x < n; x++) {
                    var square = MakePiece($"Square {x},{y}", squareSprite, (x + y) % 2 == 0 ? LightSquare : DarkSquare, -1);
                    square.localPosition = SquarePosition(x, y);
                    square.localScale = new Vector3(CellSize, CellSize, 1f);
                }
            }

            var outline = MakePiece("Food outline", circleSprite, FoodOutline, 0);
            outline.localScale = new Vector3(0.70f, 0.70f, 1f);
            var foodDot = MakePiece("Food", circleSprite, FoodColor, 1);
            foodDot.localScale = new Vector3(0.56f, 0.56f, 1f);
            foodDot.SetParent(outline, false);
            food = outline;

            capsule = MakePiece("Capsule", circleSprite, CapsuleColor, 2);
        }

        /// <summary>World diameter of the capsule for a game size. Size 0 (lost) is still drawn, small.</summary>
        public static float CapsuleDiameter(int size) {
            return 0.30f + 0.12f * size;
        }

        /// <summary>Puts the board straight onto a state, ending any glide.</summary>
        public void Show(GameEngine.State state) {
            gliding = false;
            nudgeTime = 0f;
            Place(state);
        }

        /// <summary>
        /// Glides the capsule from where it is drawn to the square in the new state,
        /// and changes its size on the way. Used for one move forward or back.
        /// </summary>
        public void GlideTo(GameEngine.State state, float seconds) {
            nudgeTime = 0f;
            glideFrom = capsule.localPosition;
            scaleFrom = capsule.localScale.x;
            PlaceFood(state);
            CapsuleX = state.x;
            CapsuleY = state.y;
            CapsuleSize = state.size;
            glideTo = SquarePosition(state.x, state.y);
            scaleTo = CapsuleDiameter(state.size);
            glideTime = 0f;
            glideSeconds = Mathf.Max(seconds, 0.01f);
            gliding = true;
        }

        /// <summary>Small visible refusal: the capsule nudges toward the blocked direction and back.</summary>
        public void Nudge(GameEngine.Direction direction) {
            if (gliding) {
                return;
            }
            nudgeDirection = direction switch {
                GameEngine.Direction.North => Vector3.up,
                GameEngine.Direction.South => Vector3.down,
                GameEngine.Direction.East => Vector3.right,
                _ => Vector3.left,
            };
            nudgeTime = 0.25f;
        }

        public void Tick(float deltaTime) {
            if (gliding) {
                glideTime += deltaTime;
                float t = Mathf.Clamp01(glideTime / glideSeconds);
                float eased = Mathf.SmoothStep(0f, 1f, t);
                capsule.localPosition = Vector3.Lerp(glideFrom, glideTo, eased);
                capsule.localScale = Vector3.one * Mathf.Lerp(scaleFrom, scaleTo, eased);
                if (t >= 1f) {
                    gliding = false;
                }
            } else if (nudgeTime > 0f) {
                nudgeTime -= deltaTime;
                float k = Mathf.Sin(Mathf.Clamp01(1f - nudgeTime / 0.25f) * Mathf.PI) * 0.18f;
                capsule.localPosition = SquarePosition(CapsuleX, CapsuleY) + nudgeDirection * k;
            }
        }

        void Place(GameEngine.State state) {
            CapsuleX = state.x;
            CapsuleY = state.y;
            CapsuleSize = state.size;
            capsule.localPosition = SquarePosition(state.x, state.y);
            capsule.localScale = Vector3.one * CapsuleDiameter(state.size);
            PlaceFood(state);
        }

        void PlaceFood(GameEngine.State state) {
            FoodX = state.foodX;
            FoodY = state.foodY;
            food.localPosition = SquarePosition(state.foodX, state.foodY);
            // After a win the last food has been eaten and none is placed.
            food.gameObject.SetActive(state.status != GameEngine.Status.Won);
        }

        static Vector3 SquarePosition(int x, int y) {
            float half = (GameEngine.BoardSize - 1) * CellSize / 2f;
            return new Vector3(x * CellSize - half, half - y * CellSize, 0f);
        }

        Transform MakePiece(string name, Sprite sprite, Color color, int order) {
            var go = new GameObject(name);
            go.transform.SetParent(root, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.color = color;
            renderer.sortingOrder = order;
            return go.transform;
        }

        // Sprites are made in code so the template needs no image files.
        // Each sprite is 1 world unit wide.
        static Sprite MakeSprite(bool circle) {
            const int size = 64;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.filterMode = FilterMode.Bilinear;
            var pixels = new Color32[size * size];
            float r = size / 2f;
            for (int y = 0; y < size; y++) {
                for (int x = 0; x < size; x++) {
                    float dx = x + 0.5f - r;
                    float dy = y + 0.5f - r;
                    float alpha = 1f;
                    if (circle) {
                        alpha = Mathf.Clamp01(r - 1f - Mathf.Sqrt(dx * dx + dy * dy) + 0.5f);
                    }
                    pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }
    }
}

