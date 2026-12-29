using UnityEditor;
using UnityEngine;

namespace Posht.EditorTools
{
    /// <summary>
    /// Звуки из Resources/Audio (их кладёт SoundScripts/install.py). Короткие удары (WAV) распакованы в памяти и играют без задержки; речь, петли и музыка (OGG) лежат сжатыми.
    /// Каналы не трогаем: стерео только у общих фонов, объявлений метро и музыки меню — это решено в самих файлах. Данные грузит сама игра (SoundLibrary), в фоне.
    /// </summary>
    public sealed class AudioImportPostprocessor : AssetPostprocessor
    {
        public override uint GetVersion() => 3;

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/_Project/Resources/Audio/")) return;
            var a = (AudioImporter)assetImporter; bool own = assetPath.Contains("/rec/"), brief = own || assetPath.EndsWith(".wav"), music = assetPath.Contains("/music/");
            a.forceToMono = own; a.loadInBackground = !own;                                                    // своя запись с диктофона: в один канал и сразу в память — игра меряет её громкость
            var s = a.defaultSampleSettings;
            s.loadType = brief ? AudioClipLoadType.DecompressOnLoad : AudioClipLoadType.CompressedInMemory;
            s.compressionFormat = AudioCompressionFormat.Vorbis; s.quality = music ? 0.75f : brief ? 0.8f : 0.65f;
            s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate; s.preloadAudioData = false;
            a.defaultSampleSettings = s;
        }
    }
}
