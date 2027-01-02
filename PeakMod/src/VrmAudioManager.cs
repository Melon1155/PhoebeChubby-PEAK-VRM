using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace PhoebeChubbyPeakMod
{
    public enum CharacterAudioCategory : byte
    {
        IdleMoving = 0,
        Falling = 1
    }

    /// <summary>
    /// Loads and caches per-character audio clips from disk (e.g. audio_phoebe/*.mp3).
    /// Clips starting with "phoebe" are played during idle/moving; clips starting with "phoeba"
    /// are played exclusively when falling from height.
    /// </summary>
    public static class VrmAudioManager
    {
        private static readonly List<AudioClip> PhoebeIdleClips = new List<AudioClip>();
        private static readonly List<AudioClip> PhoebeFallClips = new List<AudioClip>();

        private static bool _loadStarted;
        private static bool _loadCompleted;

        public static bool IsReady
        {
            get { return _loadCompleted; }
        }

        public static bool SupportsAudioForModel(string modelSourcePath)
        {
            if (string.IsNullOrEmpty(modelSourcePath)) return false;
            string fileName = Path.GetFileName(modelSourcePath);
            return string.Equals(fileName, Plugin.DefaultVrmFileName, StringComparison.OrdinalIgnoreCase);
        }

        public static int GetClipCount(CharacterAudioCategory category)
        {
            return category == CharacterAudioCategory.Falling
                ? PhoebeFallClips.Count
                : PhoebeIdleClips.Count;
        }

        public static AudioClip GetClip(CharacterAudioCategory category, int index)
        {
            List<AudioClip> list = category == CharacterAudioCategory.Falling
                ? PhoebeFallClips
                : PhoebeIdleClips;
            if (index < 0 || index >= list.Count) return null;
            return list[index];
        }

        public static int PickRandomClipIndex(CharacterAudioCategory category, int lastIndex)
        {
            List<AudioClip> list = category == CharacterAudioCategory.Falling
                ? PhoebeFallClips
                : PhoebeIdleClips;
            int count = list.Count;
            if (count <= 0) return -1;
            if (count == 1) return 0;

            int idx = UnityEngine.Random.Range(0, count);
            if (idx == lastIndex)
            {
                idx = (idx + UnityEngine.Random.Range(1, count)) % count;
            }
            return idx;
        }

        public static void BeginLoad(MonoBehaviour runner, string pluginDir)
        {
            if (_loadStarted || runner == null || string.IsNullOrEmpty(pluginDir)) return;
            _loadStarted = true;
            runner.StartCoroutine(LoadPhoebeAudioRoutine(pluginDir));
        }

        private static IEnumerator LoadPhoebeAudioRoutine(string pluginDir)
        {
            string audioDir = Path.Combine(pluginDir, "audio_phoebe");
            if (!Directory.Exists(audioDir))
            {
                Plugin.Log.LogInfo("[VrmAudioManager] No audio_phoebe folder found at '" + audioDir + "'; Phoebe voice lines disabled.");
                _loadCompleted = true;
                yield break;
            }

            string[] files = Directory.GetFiles(audioDir, "*.*", SearchOption.TopDirectoryOnly);
            Array.Sort(files, StringComparer.OrdinalIgnoreCase);

            List<string> idlePaths = new List<string>();
            List<string> fallPaths = new List<string>();

            for (int i = 0; i < files.Length; i++)
            {
                string path = files[i];
                AudioType audioType = GetAudioType(path);
                if (audioType == AudioType.UNKNOWN) continue;

                string nameNoExt = Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrEmpty(nameNoExt)) continue;

                if (nameNoExt.StartsWith("phoeba", StringComparison.OrdinalIgnoreCase))
                {
                    fallPaths.Add(path);
                }
                else if (nameNoExt.StartsWith("phoebe", StringComparison.OrdinalIgnoreCase))
                {
                    idlePaths.Add(path);
                }
            }

            for (int i = 0; i < idlePaths.Count; i++)
            {
                yield return LoadSingleClip(idlePaths[i], PhoebeIdleClips);
            }

            for (int i = 0; i < fallPaths.Count; i++)
            {
                yield return LoadSingleClip(fallPaths[i], PhoebeFallClips);
            }

            _loadCompleted = true;
            Plugin.Log.LogInfo(string.Format(
                "[VrmAudioManager] Loaded Phoebe audio: {0} idle/moving clips (phoebe*), {1} fall clips (phoeba*).",
                PhoebeIdleClips.Count, PhoebeFallClips.Count));
        }

        private static IEnumerator LoadSingleClip(string filePath, List<AudioClip> targetList)
        {
            AudioType type = GetAudioType(filePath);
            if (type == AudioType.UNKNOWN) yield break;

            string uri = new Uri(Path.GetFullPath(filePath)).AbsoluteUri;
            using (UnityWebRequest req = UnityWebRequestMultimedia.GetAudioClip(uri, type))
            {
                yield return req.SendWebRequest();

                if (req.result == UnityWebRequest.Result.Success)
                {
                    AudioClip clip = DownloadHandlerAudioClip.GetContent(req);
                    if (clip != null)
                    {
                        clip.name = Path.GetFileNameWithoutExtension(filePath);
                        targetList.Add(clip);
                    }
                }
                else
                {
                    Plugin.Log.LogWarning("[VrmAudioManager] Failed to load audio '" + Path.GetFileName(filePath) + "': " + req.error);
                }
            }
        }

        private static AudioType GetAudioType(string path)
        {
            string ext = Path.GetExtension(path);
            if (string.IsNullOrEmpty(ext)) return AudioType.UNKNOWN;
            if (string.Equals(ext, ".mp3", StringComparison.OrdinalIgnoreCase)) return AudioType.MPEG;
            if (string.Equals(ext, ".wav", StringComparison.OrdinalIgnoreCase)) return AudioType.WAV;
            if (string.Equals(ext, ".ogg", StringComparison.OrdinalIgnoreCase)) return AudioType.OGGVORBIS;
            return AudioType.UNKNOWN;
        }
    }
}
