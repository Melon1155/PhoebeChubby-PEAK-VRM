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
    /// Loads and caches per-character audio clips from disk:
    /// - 菲比啾比.vrm -> audio_phoebe/ (phoebe* idle/moving, phoeba* falling)
    /// - 糯糯.vrm     -> audio_nuonuo/ (nuonuo_fall* falling, nuonuo* idle/moving)
    /// </summary>
    public static class VrmAudioManager
    {
        private class CharacterAudioBank
        {
            public readonly List<AudioClip> IdleClips = new List<AudioClip>();
            public readonly List<AudioClip> FallClips = new List<AudioClip>();
        }

        private class AudioBankSpec
        {
            public string VrmFileName;
            public string FolderName;
            public string IdlePrefix;
            public string FallPrefix;

            public AudioBankSpec(string vrmFileName, string folderName, string idlePrefix, string fallPrefix)
            {
                VrmFileName = vrmFileName;
                FolderName = folderName;
                IdlePrefix = idlePrefix;
                FallPrefix = fallPrefix;
            }
        }

        private static readonly AudioBankSpec[] BankSpecs = new AudioBankSpec[]
        {
            new AudioBankSpec(Plugin.DefaultVrmFileName, "audio_phoebe", "phoebe", "phoeba"),
            new AudioBankSpec("糯糯.vrm", "audio_nuonuo", "nuonuo", "nuonuo_fall")
        };

        private static readonly Dictionary<string, CharacterAudioBank> BanksByVrm =
            new Dictionary<string, CharacterAudioBank>(StringComparer.OrdinalIgnoreCase);

        private static bool _loadStarted;
        private static bool _loadCompleted;

        public static bool IsReady
        {
            get { return _loadCompleted; }
        }

        private static CharacterAudioBank GetBank(string modelSourcePath)
        {
            if (string.IsNullOrEmpty(modelSourcePath)) return null;
            string fileName = Path.GetFileName(modelSourcePath);
            if (string.IsNullOrEmpty(fileName)) return null;
            CharacterAudioBank bank;
            if (BanksByVrm.TryGetValue(fileName, out bank)) return bank;
            return null;
        }

        public static bool SupportsAudioForModel(string modelSourcePath)
        {
            CharacterAudioBank bank = GetBank(modelSourcePath);
            return bank != null && (bank.IdleClips.Count > 0 || bank.FallClips.Count > 0);
        }

        public static int GetClipCount(string modelSourcePath, CharacterAudioCategory category)
        {
            CharacterAudioBank bank = GetBank(modelSourcePath);
            if (bank == null) return 0;
            return category == CharacterAudioCategory.Falling
                ? bank.FallClips.Count
                : bank.IdleClips.Count;
        }

        public static AudioClip GetClip(string modelSourcePath, CharacterAudioCategory category, int index)
        {
            CharacterAudioBank bank = GetBank(modelSourcePath);
            if (bank == null) return null;
            List<AudioClip> list = category == CharacterAudioCategory.Falling
                ? bank.FallClips
                : bank.IdleClips;
            if (index < 0 || index >= list.Count) return null;
            return list[index];
        }

        public static int PickRandomClipIndex(string modelSourcePath, CharacterAudioCategory category, int lastIndex)
        {
            CharacterAudioBank bank = GetBank(modelSourcePath);
            if (bank == null) return -1;
            List<AudioClip> list = category == CharacterAudioCategory.Falling
                ? bank.FallClips
                : bank.IdleClips;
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
            runner.StartCoroutine(LoadAllBanksRoutine(pluginDir));
        }

        private static IEnumerator LoadAllBanksRoutine(string pluginDir)
        {
            for (int b = 0; b < BankSpecs.Length; b++)
            {
                AudioBankSpec spec = BankSpecs[b];
                string audioDir = Path.Combine(pluginDir, spec.FolderName);
                if (!Directory.Exists(audioDir))
                {
                    Plugin.Log.LogInfo("[VrmAudioManager] No '" + spec.FolderName + "' folder found; skipping audio for " + spec.VrmFileName + ".");
                    continue;
                }

                CharacterAudioBank bank = new CharacterAudioBank();
                BanksByVrm[spec.VrmFileName] = bank;

                string[] files = Directory.GetFiles(audioDir, "*.*", SearchOption.TopDirectoryOnly);
                Array.Sort(files, StringComparer.OrdinalIgnoreCase);

                List<string> idlePaths = new List<string>();
                List<string> fallPaths = new List<string>();

                for (int i = 0; i < files.Length; i++)
                {
                    string path = files[i];
                    if (GetAudioType(path) == AudioType.UNKNOWN) continue;

                    string nameNoExt = Path.GetFileNameWithoutExtension(path);
                    if (string.IsNullOrEmpty(nameNoExt)) continue;

                    // Check FallPrefix first so "nuonuo_fall_*" matches falling before "nuonuo*"
                    if (!string.IsNullOrEmpty(spec.FallPrefix) &&
                        nameNoExt.StartsWith(spec.FallPrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        fallPaths.Add(path);
                    }
                    else if (!string.IsNullOrEmpty(spec.IdlePrefix) &&
                             nameNoExt.StartsWith(spec.IdlePrefix, StringComparison.OrdinalIgnoreCase))
                    {
                        idlePaths.Add(path);
                    }
                }

                for (int i = 0; i < idlePaths.Count; i++)
                {
                    yield return LoadSingleClip(idlePaths[i], bank.IdleClips);
                }

                for (int i = 0; i < fallPaths.Count; i++)
                {
                    yield return LoadSingleClip(fallPaths[i], bank.FallClips);
                }

                Plugin.Log.LogInfo(string.Format(
                    "[VrmAudioManager] Loaded {0} ({1}): {2} idle/moving clips ({3}*), {4} fall clips ({5}*).",
                    spec.VrmFileName, spec.FolderName, bank.IdleClips.Count, spec.IdlePrefix, bank.FallClips.Count, spec.FallPrefix));
            }

            _loadCompleted = true;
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
