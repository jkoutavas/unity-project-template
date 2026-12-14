using UnityEngine;
using com.heynow.games;

namespace com.heynow.project {
    // Owns the GameEngine for this scene. Other scripts reference this component.
    public class GameEngineMB : MonoBehaviour {
        public GameEngine Engine { get; private set; }

        // Awake runs before any Start, so CapsuleMB can subscribe in Start.
        void Awake() {
            Engine = new GameEngine();
        }
    }
}
