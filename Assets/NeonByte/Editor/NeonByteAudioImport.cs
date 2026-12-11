using UnityEditor;
using UnityEngine;

namespace NeonByte.EditorTools
{
    /// <summary>Imports the soundtrack as a streamed Vorbis clip so it does not sit decompressed in memory.</summary>
    public sealed class NeonByteAudioImport : AssetPostprocessor
    {
        void OnPreprocessAudio()
        {
            string path = assetPath.Replace('\\', '/');
            if (!path.EndsWith("Resources/NeonByte/NeonDrive.ogg")) return;
            var importer = (AudioImporter)assetImporter;
            AudioImporterSampleSettings s = importer.defaultSampleSettings;
            s.loadType = AudioClipLoadType.Streaming;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.7f;
            importer.defaultSampleSettings = s;
            importer.loadInBackground = true;
        }
    }
}
