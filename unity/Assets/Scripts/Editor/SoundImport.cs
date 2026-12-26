using UnityEditor;
using UnityEngine;

namespace Zhulu.Editor
{
    sealed class SoundImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            bool music=assetPath.StartsWith("Assets/Resources/ZhuluAudio/Music/");
            bool voice=assetPath.StartsWith("Assets/Resources/ZhuluVoices/") ||
                assetPath.StartsWith("Assets/Resources/ZhuluComic/");
            if(!music&&!voice&&!assetPath.StartsWith("Assets/Resources/ZhuluAudio/Sfx/"))return;
            var importer=(AudioImporter)assetImporter;
            var clip=importer.defaultSampleSettings;
            clip.loadType=music&&!assetPath.Contains("/st")?AudioClipLoadType.Streaming:AudioClipLoadType.CompressedInMemory;
            clip.compressionFormat=AudioCompressionFormat.Vorbis;
            clip.quality=music?.46f:.37f;
            clip.sampleRateSetting=AudioSampleRateSetting.PreserveSampleRate;
            clip.preloadAudioData=clip.loadType!=AudioClipLoadType.Streaming;
            importer.forceToMono=!music;
            importer.defaultSampleSettings=clip;
        }
    }
}
