using UnityEditor;
using UnityEngine;

namespace com.heynow.project.Editor {
    /// <summary>
    /// Applies sharper default texture filtering (Trilinear + Aniso 8) to newly
    /// imported textures. Uses <see cref="AssetImporter.importSettingsMissing"/> so
    /// already-imported textures with custom settings are never overwritten.
    /// </summary>
    public class TextureImportDefaults : AssetPostprocessor {
        void OnPreprocessTexture() {
            if (!assetImporter.importSettingsMissing) {
                return;
            }
            var importer = (TextureImporter)assetImporter;
            importer.filterMode = FilterMode.Trilinear;
            importer.anisoLevel = 8;
        }
    }
}
