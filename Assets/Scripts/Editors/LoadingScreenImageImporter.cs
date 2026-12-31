// LoadingScreenImageImporter.cs
// Location: Assets/Scripts/Editor/LoadingScreenImageImporter.cs
//
// Editor only. Gives every image dropped into Assets/Resources/LoadingScreens/
// the right import settings, so adding a screenshot is just "drop the file in".
//
// Why it's needed: by default Unity resizes textures to power-of-two sizes
// (e.g. 2048 x 1024), which would squash a 16:9 screenshot.
//
// These settings are re-applied on every import, so change them HERE rather
// than in the Inspector for images in this folder.

#if UNITY_EDITOR
using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace RelaxingDrive.EditorTools
{
    public class LoadingScreenImageImporter : AssetPostprocessor
    {
        private const string Folder = "Assets/Resources/LoadingScreens/";
        private const string LogoFileName = "Logo";

        // Plenty for a 1080p screen or the Deck, and about a quarter of the
        // memory of a full 4K (2x) capture.
        private const int MaxSize = 2048;

        // Unity calls this just before it imports any texture.
        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(Folder, StringComparison.OrdinalIgnoreCase)) return;

            bool isLogo = string.Equals(Path.GetFileNameWithoutExtension(assetPath), LogoFileName,
                                        StringComparison.OrdinalIgnoreCase);

            var importer = (TextureImporter)assetImporter;
            importer.textureType = TextureImporterType.Default;
            importer.npotScale = TextureImporterNPOTScale.None;  // keep the real shape
            importer.mipmapEnabled = false;                      // always drawn full size, so not needed
            importer.wrapMode = TextureWrapMode.Clamp;           // no stray line at the edges
            importer.alphaIsTransparency = isLogo;               // clean edges around the logo
            importer.maxTextureSize = MaxSize;
            importer.textureCompression = TextureImporterCompression.CompressedHQ; // keeps skies smooth
        }
    }
}
#endif