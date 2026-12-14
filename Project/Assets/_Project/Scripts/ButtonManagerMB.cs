using UnityEngine;

namespace com.heynow.project {
    public class ButtonManagerMB : MonoBehaviour {
        public GameEngineMB gameEngine;

        void Awake() {
            if (gameEngine == null) {
                gameEngine = FindFirstObjectByType<GameEngineMB>();
            }
        }

        public void OnGrowButtonPress() => gameEngine.Engine.Grow();

        public void OnShrinkButtonPress() => gameEngine.Engine.Shrink();
    }
}
