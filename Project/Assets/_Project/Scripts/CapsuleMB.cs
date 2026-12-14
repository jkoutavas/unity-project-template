using UnityEngine;
using com.csutil.model.immutable;

namespace com.heynow.project {
    public class CapsuleMB : MonoBehaviour {
        public GameEngineMB gameEngine;

        void Awake() {
            if (gameEngine == null) {
                gameEngine = FindFirstObjectByType<GameEngineMB>();
            }
        }

        void Start() {
            gameEngine.Engine.GetStore().AddStateChangeListener(state => state.size, (size) => {
                transform.localScale = new Vector3(size, size, size);
            });
        }

        void Update() {
        }
    }
}
