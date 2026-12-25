using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools
{
    /// <summary>Записи из Resources/Audio: длинный фон читается с диска, петля тачки — сжатой в памяти, удары распакованы и играют без задержки.</summary>
    public sealed class AudioImportPostprocessor : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Project/Resources/Audio/")) return;
            var a = (AudioImporter)assetImporter; bool ambience = assetPath.Contains("/amb_");
            a.forceToMono = true; a.loadInBackground = ambience;
            var s = a.defaultSampleSettings;
            s.loadType = ambience ? AudioClipLoadType.Streaming : assetPath.Contains("cart_roll") ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = ambience ? 0.5f : 0.7f;
            a.defaultSampleSettings = s;
        }
    }
}
