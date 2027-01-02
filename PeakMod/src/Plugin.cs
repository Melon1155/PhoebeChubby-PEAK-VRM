using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using ExitGames.Client.Photon;
using HarmonyLib;
using Photon.Pun;
using Photon.Realtime;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace PhoebeChubbyPeakMod
{
    [BepInPlugin(PluginGuid, PluginName, PluginVersion)]
    public class Plugin : BaseUnityPlugin, IInRoomCallbacks, IMatchmakingCallbacks, IOnEventCallback
    {
        public const string PluginGuid = "com.nazhivka.peak.phoebechubby";
        public const string PluginName = "PhoebeChubby VRM Character";
        public const string PluginVersion = "1.3.0";
        private const string PhotonPropKey = "PhoebeChubbyVRM";
        private const byte PhotonAudioEventCode = 173;

        public static Plugin Instance;
        public static ManualLogSource Log;

        public static ConfigEntry<bool> CfgEnabled;
        public static ConfigEntry<string> CfgVrmFileName;
        public static ConfigEntry<string> CfgLanguage;
        public static ConfigEntry<float> CfgModelScale;
        public static ConfigEntry<float> CfgHeightOffset;
        public static ConfigEntry<float> CfgModelBrightness;
        public static ConfigEntry<bool> CfgToonFlatShading;
        public static ConfigEntry<bool> CfgEnableOutlines;
        public static ConfigEntry<float> CfgOutlineScale;
        public static ConfigEntry<bool> CfgAnchorFeetToGround;
        public static ConfigEntry<bool> CfgHideHeadInFirstPerson;
        public static ConfigEntry<bool> CfgHideTorsoInFirstPerson;
        public static ConfigEntry<bool> CfgHideLimbsInFirstPerson;
        public static ConfigEntry<bool> CfgEnableSpringBones;
        public static ConfigEntry<bool> CfgEnableExpressions;
        public static ConfigEntry<bool> CfgEnableCharacterAudio;
        public static ConfigEntry<bool> CfgEnableIdleAudio;
        public static ConfigEntry<float> CfgAudioVolume;
        public static ConfigEntry<float> CfgFallAudioMinHeight;
        public static ConfigEntry<float> CfgIdleAudioInterval;
        public static ConfigEntry<bool> CfgMultiplayerSync;
        public static ConfigEntry<bool> CfgReplaceAllPlayersLocally;
        public static ConfigEntry<bool> CfgReplacePassportDummy;
        public static ConfigEntry<string> CfgToggleModelKey;
        public static ConfigEntry<string> CfgCycleExpressionKey;
        public static ConfigEntry<string> CfgToggleGuiKey;

        public const string DefaultVrmFileName = "菲比啾比.vrm";

        private class CharacterOption
        {
            public string FileName;
            public string FullPath;
            public string DisplayName;
        }

        /// <summary>Bundled characters: menu sort order and display names. Unknown VRMs sort after these.</summary>
        private class KnownCharacter
        {
            public string FileName;
            public string EnglishName;
            public string ChineseName;

            public KnownCharacter(string fileName, string englishName, string chineseName)
            {
                FileName = fileName;
                EnglishName = englishName;
                ChineseName = chineseName;
            }
        }

        private static readonly KnownCharacter[] KnownCharacters = new KnownCharacter[]
        {
            new KnownCharacter(DefaultVrmFileName, "Phoebe (菲比)", "菲比啾比 (Phoebe)"),
            new KnownCharacter("糯糯.vrm", "Nuonuo (糯糯)", "弗糯糯 (Nuonuo)"),
        };

        private Harmony _harmony;
        private readonly List<CharacterOption> _availableCharacters = new List<CharacterOption>();
        private readonly HashSet<string> _loggedVrmFallbacks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        private string _localManualExpression = "Auto";
        private float _nextSyncCheckTime;
        private bool _guiOpen;
        private Rect _guiRect = new Rect(24f, 24f, 380f, 660f);
        private Vector2 _guiScrollPos = Vector2.zero;
        private string _statusToast = "";
        private float _toastTimer;
        private Font _cjkFont;
        private bool _cjkFontInitialized;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            BindConfigs();
            RefreshAvailableCharacters();
            VrmAudioManager.BeginLoad(this, Path.GetDirectoryName(Info.Location));

            _harmony = new Harmony(PluginGuid);
            _harmony.PatchAll(Assembly.GetExecutingAssembly());

            SceneManager.sceneLoaded += OnSceneLoaded;
            PhotonNetwork.AddCallbackTarget(this);

            Log.LogInfo(PluginName + " v" + PluginVersion + " initialized! Press " +
                CfgToggleModelKey.Value + " to toggle VRM, " +
                CfgCycleExpressionKey.Value + " to cycle expressions, " +
                CfgToggleGuiKey.Value + " for tuning menu.");
        }

        private void OnDestroy()
        {
            SetGuiOpen(false);
            SceneManager.sceneLoaded -= OnSceneLoaded;
            PhotonNetwork.RemoveCallbackTarget(this);
            if (_harmony != null)
            {
                _harmony.UnpatchSelf();
            }
        }

        private void BindConfigs()
        {
            CfgEnabled = Config.Bind("General", "Enabled", true,
                "Enable the VRM character model for your scout.");
            CfgVrmFileName = Config.Bind("General", "VrmFileName", DefaultVrmFileName,
                "VRM filename inside this plugin folder (or an absolute path to any VRM 1.0 / 0.x file).");
            CfgLanguage = Config.Bind("General", "Language", "Auto",
                "UI language: Auto, en (English), or zh (简体中文).");

            CfgModelScale = Config.Bind("Appearance", "ModelScale", 2.0f,
                new ConfigDescription("Uniform scale multiplier for the VRM character.",
                    new AcceptableValueRange<float>(0.6f, 3.0f)));
            CfgHeightOffset = Config.Bind("Appearance", "HeightOffset", 0.0f,
                new ConfigDescription("Vertical offset in meters to fine-tune foot placement.",
                    new AcceptableValueRange<float>(-0.5f, 0.5f)));
            CfgModelBrightness = Config.Bind("Appearance", "ModelBrightness", 0.50f,
                new ConfigDescription("Albedo brightness multiplier so anime VRM textures look crisp without bloom blowout.",
                    new AcceptableValueRange<float>(0.25f, 1.30f)));
            CfgToonFlatShading = Config.Bind("Appearance", "ToonFlatShading", true,
                "Use crisp flat anime Toon shading (matches 2D illustration style without muddy PBR shadows).");
            CfgEnableOutlines = Config.Bind("Appearance", "EnableOutlines", true,
                "Render MToon dark ink outlines around the character using the VRM's built-in outline settings & masks.");
            CfgOutlineScale = Config.Bind("Appearance", "OutlineThickness", 1.0f,
                new ConfigDescription("Multiplier for MToon outline thickness.",
                    new AcceptableValueRange<float>(0.0f, 2.0f)));
            CfgAnchorFeetToGround = Config.Bind("Appearance", "AnchorFeetToGround", true,
                "Shift chibi hips down when upright so feet plant on the ground instead of floating.");

            CfgHideHeadInFirstPerson = Config.Bind("FirstPerson", "HideHeadInFirstPerson", true,
                "Render head/hair/hat as ShadowsOnly in first-person so they never block your camera (still visible in mirrors).");
            CfgHideTorsoInFirstPerson = Config.Bind("FirstPerson", "HideTorsoInFirstPerson", true,
                "Render main torso/collar/ribbons as ShadowsOnly in first-person so only arms and legs are visible (still visible in mirrors).");
            CfgHideLimbsInFirstPerson = Config.Bind("FirstPerson", "HideLimbsInFirstPerson", false,
                "Also hide arms and legs in first-person (off by default so you can see your character's arms and legs).");

            CfgEnableSpringBones = Config.Bind("Animation", "EnableSpringBones", true,
                "Simulate VRM 1.0 hair and ribbon spring-bone physics.");
            CfgEnableExpressions = Config.Bind("Animation", "EnableExpressions", true,
                "Enable automatic blinking, voice chat lip-sync, and gameplay facial reactions.");

            CfgEnableCharacterAudio = Config.Bind("Audio", "EnableCharacterAudio", true,
                "Enable character voice audio (currently Phoebe: phoebe* for idle/moving, phoeba* when falling).");
            CfgEnableIdleAudio = Config.Bind("Audio", "EnableIdleAudio", true,
                "Play random idle/moving voice lines (phoebe*) periodically.");
            CfgAudioVolume = Config.Bind("Audio", "AudioVolume", 0.75f,
                new ConfigDescription("Volume multiplier for character voice lines.",
                    new AcceptableValueRange<float>(0.0f, 1.5f)));
            CfgFallAudioMinHeight = Config.Bind("Audio", "FallAudioMinHeight", 4.0f,
                new ConfigDescription("Minimum fall drop height in meters before triggering falling audio (phoeba*).",
                    new AcceptableValueRange<float>(1.5f, 15.0f)));
            CfgIdleAudioInterval = Config.Bind("Audio", "IdleAudioInterval", 20.0f,
                new ConfigDescription("Average seconds between idle/moving voice lines.",
                    new AcceptableValueRange<float>(5.0f, 60.0f)));

            CfgMultiplayerSync = Config.Bind("Multiplayer", "MultiplayerSync", true,
                "Sync your VRM state via Photon CustomProperties so friends with this mod see your chosen character.");
            CfgReplaceAllPlayersLocally = Config.Bind("Multiplayer", "ReplaceAllPlayersLocally", false,
                "Force every player scout to appear as your selected character on your screen.");
            CfgReplacePassportDummy = Config.Bind("Appearance", "ReplacePassportDummy", true,
                "Also show your selected character in the Passport customization preview.");

            CfgToggleModelKey = Config.Bind("Hotkeys", "ToggleModelKey", "F8",
                "Key to toggle the VRM character on/off.");
            CfgCycleExpressionKey = Config.Bind("Hotkeys", "CycleExpressionKey", "F7",
                "Key to cycle facial expressions (Auto, 菲八, happy, angry, sad, relaxed, surprised).");
            CfgToggleGuiKey = Config.Bind("Hotkeys", "ToggleGuiKey", "F9",
                "Key to toggle the in-game VRM tuning panel.");
        }

        public void RefreshAvailableCharacters()
        {
            _availableCharacters.Clear();
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            string pluginDir = Path.GetDirectoryName(Info.Location);
            if (!string.IsNullOrEmpty(pluginDir) && Directory.Exists(pluginDir))
            {
                string[] vrms = Directory.GetFiles(pluginDir, "*.vrm", SearchOption.AllDirectories);
                Array.Sort(vrms, StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < vrms.Length; i++)
                {
                    string fileName = Path.GetFileName(vrms[i]);
                    if (seen.Add(fileName))
                    {
                        CharacterOption opt = new CharacterOption();
                        opt.FileName = fileName;
                        opt.FullPath = vrms[i];
                        opt.DisplayName = FormatCharacterDisplayName(fileName);
                        _availableCharacters.Add(opt);
                    }
                }
            }

            // Ensure Phoebe appears first, Nuonuo second, then any other custom VRMs alphabetically
            _availableCharacters.Sort(CompareCharacterOptions);
        }

        private static int CompareCharacterOptions(CharacterOption a, CharacterOption b)
        {
            int pa = GetCharacterSortPriority(a.FileName);
            int pb = GetCharacterSortPriority(b.FileName);
            if (pa != pb) return pa.CompareTo(pb);
            return string.Compare(a.FileName, b.FileName, StringComparison.OrdinalIgnoreCase);
        }

        private static int GetCharacterSortPriority(string fileName)
        {
            for (int i = 0; i < KnownCharacters.Length; i++)
            {
                if (string.Equals(fileName, KnownCharacters[i].FileName, StringComparison.OrdinalIgnoreCase)) return i;
            }
            return KnownCharacters.Length;
        }

        private static bool IsChinese()
        {
            string lang = CfgLanguage != null ? CfgLanguage.Value : "Auto";
            if (string.Equals(lang, "zh", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(lang, "cn", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(lang, "zh-CN", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            if (string.Equals(lang, "en", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }
            SystemLanguage sysLang = Application.systemLanguage;
            return sysLang == SystemLanguage.Chinese ||
                   sysLang == SystemLanguage.ChineseSimplified ||
                   sysLang == SystemLanguage.ChineseTraditional;
        }

        private static string L(string en, string zh)
        {
            return IsChinese() ? zh : en;
        }

        private static string FormatExpressionName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return L("Auto", "自动");
            if (!IsChinese()) return raw;
            if (string.Equals(raw, "Auto", StringComparison.OrdinalIgnoreCase)) return "自动";
            if (string.Equals(raw, "happy", StringComparison.OrdinalIgnoreCase)) return "开心";
            if (string.Equals(raw, "angry", StringComparison.OrdinalIgnoreCase)) return "生气";
            if (string.Equals(raw, "sad", StringComparison.OrdinalIgnoreCase)) return "难过";
            if (string.Equals(raw, "relaxed", StringComparison.OrdinalIgnoreCase)) return "放松";
            if (string.Equals(raw, "surprised", StringComparison.OrdinalIgnoreCase)) return "惊讶";
            if (string.Equals(raw, "star eyes", StringComparison.OrdinalIgnoreCase)) return "星星眼";
            return raw;
        }

        private static string FormatCharacterDisplayName(string fileName)
        {
            for (int i = 0; i < KnownCharacters.Length; i++)
            {
                KnownCharacter kc = KnownCharacters[i];
                if (string.Equals(fileName, kc.FileName, StringComparison.OrdinalIgnoreCase))
                    return IsChinese() ? kc.ChineseName : kc.EnglishName;
            }
            return Path.GetFileNameWithoutExtension(fileName);
        }

        public void SelectCharacter(string fileName)
        {
            if (string.IsNullOrEmpty(fileName)) return;
            CfgVrmFileName.Value = fileName;
            _localManualExpression = "Auto";
            Config.Save();
            PublishLocalPhotonState();
            RefreshAllCharacters();
            RefreshPassportDummies();
            ShowToast(L("Character: ", "已切换角色: ") + FormatCharacterDisplayName(fileName));
        }

        public VrmModelAsset GetOrLoadVrmAsset()
        {
            return GetOrLoadVrmAsset(CfgVrmFileName.Value);
        }

        /// <summary>
        /// Loads the requested VRM. If it is missing or fails to load, falls back to your own selected
        /// character, then to the first VRM in the plugin folder. Each fallback is logged once.
        /// </summary>
        public VrmModelAsset GetOrLoadVrmAsset(string requestedNameOrPath)
        {
            List<string> candidates = new List<string>();
            candidates.Add(requestedNameOrPath);
            candidates.Add(CfgVrmFileName.Value);
            if (_availableCharacters.Count == 0) RefreshAvailableCharacters();
            if (_availableCharacters.Count > 0) candidates.Add(_availableCharacters[0].FullPath);

            for (int i = 0; i < candidates.Count; i++)
            {
                string resolved = ResolveVrmPath(candidates[i]);
                if (string.IsNullOrEmpty(resolved)) continue;

                VrmModelAsset asset = VrmLoader.LoadAsset(resolved);
                if (asset == null) continue;

                if (i > 0 && _loggedVrmFallbacks.Add(requestedNameOrPath ?? ""))
                {
                    Log.LogWarning("[PhoebeChubby] VRM '" + requestedNameOrPath + "' is not available or failed to load; showing '" +
                        Path.GetFileName(resolved) + "' instead.");
                }
                return asset;
            }

            if (_loggedVrmFallbacks.Add(requestedNameOrPath ?? ""))
            {
                Log.LogError("[PhoebeChubby] Could not load VRM file '" + requestedNameOrPath + "' or any fallback. Place .vrm files next to PhoebeChubbyPeakMod.dll.");
            }
            return null;
        }

        /// <summary>
        /// Reduces a filename received from another player to a bare name of a VRM that exists in the
        /// local plugin folder. Returns null for anything else (paths, unknown files), so remote players
        /// can never make this client open files outside the plugin folder.
        /// </summary>
        private string SanitizeRemoteVrmName(string remoteName)
        {
            if (string.IsNullOrEmpty(remoteName)) return null;
            if (remoteName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;
            if (!remoteName.EndsWith(".vrm", StringComparison.OrdinalIgnoreCase)) return null;

            for (int i = 0; i < _availableCharacters.Count; i++)
            {
                if (string.Equals(_availableCharacters[i].FileName, remoteName, StringComparison.OrdinalIgnoreCase))
                {
                    return _availableCharacters[i].FileName;
                }
            }
            return null;
        }

        private string ResolveVrmPath(string configured)
        {
            if (string.IsNullOrEmpty(configured)) return null;
            if (Path.IsPathRooted(configured) && File.Exists(configured)) return configured;

            string pluginDir = Path.GetDirectoryName(Info.Location);
            string direct = Path.Combine(pluginDir, configured);
            if (File.Exists(direct)) return direct;

            string subVrm = Path.Combine(Path.Combine(pluginDir, "VRM"), configured);
            if (File.Exists(subVrm)) return subVrm;

            string justName = Path.GetFileName(configured);
            if (!string.IsNullOrEmpty(justName) && Directory.Exists(pluginDir))
            {
                string[] allVrms = Directory.GetFiles(pluginDir, "*.vrm", SearchOption.AllDirectories);
                for (int i = 0; i < allVrms.Length; i++)
                {
                    if (string.Equals(Path.GetFileName(allVrms[i]), justName, StringComparison.OrdinalIgnoreCase))
                    {
                        return allVrms[i];
                    }
                }
            }

            return null;
        }

        private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            PublishLocalPhotonState();
            _nextSyncCheckTime = Time.unscaledTime + 1.0f;
        }

        private void Update()
        {
            HandleHotkeys();

            if (_toastTimer > 0f)
            {
                _toastTimer -= Time.unscaledDeltaTime;
            }

            if (Time.unscaledTime >= _nextSyncCheckTime)
            {
                _nextSyncCheckTime = Time.unscaledTime + 1.0f;
                RefreshAllCharacters();
            }
        }

        private void HandleHotkeys()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (WasKeyPressed(kb, CfgToggleModelKey.Value))
            {
                CfgEnabled.Value = !CfgEnabled.Value;
                PublishLocalPhotonState();
                RefreshAllCharacters();
                RefreshPassportDummies();
                ShowToast(L("VRM Character: ", "VRM 模型: ") + (CfgEnabled.Value ? L("ON", "开启") : L("OFF", "关闭")));
            }

            if (WasKeyPressed(kb, CfgCycleExpressionKey.Value))
            {
                if (Character.localCharacter != null)
                {
                    VrmAvatarController ctrl = Character.localCharacter.GetComponent<VrmAvatarController>();
                    if (ctrl != null && ctrl.IsActive)
                    {
                        string expr = ctrl.Expressions.CycleManualExpression();
                        _localManualExpression = expr;
                        PublishLocalPhotonState();
                        RefreshPassportDummies();
                        ShowToast(L("Expression: ", "表情: ") + FormatExpressionName(expr));
                    }
                }
            }

            if (WasKeyPressed(kb, CfgToggleGuiKey.Value))
            {
                SetGuiOpen(!_guiOpen);
            }
        }

        /// <summary>
        /// While the menu is open, config changes are kept in memory so dragging a slider doesn't
        /// rewrite the .cfg file every frame. Everything is saved once when the menu closes.
        /// </summary>
        private void SetGuiOpen(bool open)
        {
            if (open == _guiOpen) return;
            _guiOpen = open;
            if (open)
            {
                Config.SaveOnConfigSet = false;
                RefreshAvailableCharacters();
            }
            else
            {
                Config.SaveOnConfigSet = true;
                Config.Save();
            }
        }

        private static void ResetToDefault<T>(ConfigEntry<T> entry)
        {
            entry.Value = (T)entry.DefaultValue;
        }

        private static bool WasKeyPressed(Keyboard kb, string keyName)
        {
            if (string.IsNullOrEmpty(keyName)) return false;
            try
            {
                Key key = (Key)Enum.Parse(typeof(Key), keyName, true);
                return kb[key].wasPressedThisFrame;
            }
            catch
            {
                return false;
            }
        }

        private void ShowToast(string message)
        {
            _statusToast = message;
            _toastTimer = 2.5f;
            Log.LogInfo("[PhoebeChubby] " + message);
        }

        public void PublishLocalPhotonState()
        {
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;

            // With sync off, publish "0" so friends stop seeing your VRM instead of keeping a stale value.
            string state = "0";
            if (CfgMultiplayerSync.Value && CfgEnabled.Value)
            {
                string fileName = Path.GetFileName(CfgVrmFileName.Value ?? DefaultVrmFileName);
                string expr = string.IsNullOrEmpty(_localManualExpression) ? "Auto" : _localManualExpression;
                state = "1|" + fileName + "|" + expr;
            }

            // Custom properties persist on the player and reach late joiners automatically,
            // so only send when the value actually changes.
            object current;
            Hashtable existing = PhotonNetwork.LocalPlayer.CustomProperties;
            if (existing != null && existing.TryGetValue(PhotonPropKey, out current) &&
                current != null && string.Equals(current.ToString(), state, StringComparison.Ordinal))
            {
                return;
            }

            Hashtable props = new Hashtable();
            props[PhotonPropKey] = state;
            PhotonNetwork.LocalPlayer.SetCustomProperties(props, null, null);
        }

        public void BroadcastCharacterAudio(CharacterAudioCategory category, int clipIndex)
        {
            if (!CfgMultiplayerSync.Value || !CfgEnabled.Value) return;
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;

            try
            {
                object[] payload = new object[]
                {
                    PhotonNetwork.LocalPlayer.ActorNumber,
                    (byte)category,
                    clipIndex
                };
                RaiseEventOptions opts = new RaiseEventOptions();
                opts.Receivers = ReceiverGroup.Others;
                PhotonNetwork.RaiseEvent(PhotonAudioEventCode, payload, opts, SendOptions.SendUnreliable);
            }
            catch (Exception ex)
            {
                Log.LogWarning("[PhoebeChubby] Failed to broadcast character audio: " + ex.Message);
            }
        }

        public void OnEvent(EventData photonEvent)
        {
            if (photonEvent == null || photonEvent.Code != PhotonAudioEventCode) return;
            if (!CfgMultiplayerSync.Value) return;

            object[] payload = photonEvent.CustomData as object[];
            if (payload == null || payload.Length < 3) return;

            try
            {
                int actorNumber = Convert.ToInt32(payload[0]);
                CharacterAudioCategory category = (CharacterAudioCategory)Convert.ToByte(payload[1]);
                int clipIndex = Convert.ToInt32(payload[2]);

                if (PhotonNetwork.LocalPlayer != null && actorNumber == PhotonNetwork.LocalPlayer.ActorNumber)
                {
                    return;
                }

                if (Character.AllCharacters == null) return;
                for (int i = 0; i < Character.AllCharacters.Count; i++)
                {
                    Character ch = Character.AllCharacters[i];
                    if (ch == null || ch.IsLocal) continue;
                    PhotonView pv = ch.refs != null ? ch.refs.view : ch.photonView;
                    if (pv != null && pv.Owner != null && pv.Owner.ActorNumber == actorNumber)
                    {
                        VrmAvatarController ctrl = ch.GetComponent<VrmAvatarController>();
                        if (ctrl != null && ctrl.IsActive)
                        {
                            ctrl.PlaySyncedVoiceClip(category, clipIndex);
                        }
                        break;
                    }
                }
            }
            catch
            {
                // Ignore malformed remote audio packets
            }
        }

        public bool TryResolveCharacterVrm(Character ch, out string requestedFileName, out string requestedExpression)
        {
            requestedFileName = CfgVrmFileName.Value;
            requestedExpression = _localManualExpression;
            if (ch == null || ch.isBot || ch.isScoutmaster) return false;
            if (CfgReplaceAllPlayersLocally.Value) return CfgEnabled.Value;

            if (ch.IsLocal)
            {
                return CfgEnabled.Value;
            }

            if (!CfgMultiplayerSync.Value) return false;

            requestedExpression = "Auto";
            PhotonView pv = ch.refs != null ? ch.refs.view : ch.photonView;
            if (pv != null && pv.Owner != null && pv.Owner.CustomProperties != null)
            {
                object val;
                if (pv.Owner.CustomProperties.TryGetValue(PhotonPropKey, out val) && val != null)
                {
                    string s = val.ToString();
                    if (string.Equals(s, "1", StringComparison.Ordinal))
                    {
                        requestedFileName = DefaultVrmFileName;
                        return true;
                    }
                    if (s.StartsWith("1|", StringComparison.Ordinal))
                    {
                        string[] parts = s.Split('|');
                        string remoteName = (parts.Length >= 2) ? parts[1].Trim() : "";
                        if (string.IsNullOrEmpty(remoteName)) remoteName = DefaultVrmFileName;

                        if (parts.Length >= 3 && !string.IsNullOrEmpty(parts[2]))
                        {
                            requestedExpression = parts[2].Trim();
                        }

                        string safeName = SanitizeRemoteVrmName(remoteName);
                        if (safeName != null)
                        {
                            requestedFileName = safeName;
                        }
                        else
                        {
                            // Unknown or unsafe name: show your own selected character instead.
                            requestedFileName = CfgVrmFileName.Value;
                            if (_loggedVrmFallbacks.Add("remote:" + remoteName))
                            {
                                Log.LogWarning("[PhoebeChubby] " + (pv.Owner.NickName ?? "A player") + " uses VRM '" + remoteName +
                                    "', which is not in your plugin folder. Showing your selected character for them instead.");
                            }
                        }
                        return true;
                    }
                    return false;
                }
            }
            return false;
        }

        public void ApplyToCharacter(Character ch)
        {
            if (ch == null || ch.isBot || ch.isScoutmaster) return;

            string requestedFileName;
            string requestedExpression;
            bool wantVrm = TryResolveCharacterVrm(ch, out requestedFileName, out requestedExpression);
            VrmAvatarController ctrl = ch.GetComponent<VrmAvatarController>();

            if (!wantVrm)
            {
                if (ctrl != null && ctrl.IsActive)
                {
                    ctrl.SetAvatarActive(false, null);
                }
                return;
            }

            VrmModelAsset asset = GetOrLoadVrmAsset(requestedFileName);
            if (asset == null) return;

            if (ctrl == null)
            {
                ctrl = ch.gameObject.AddComponent<VrmAvatarController>();
                ctrl.InitializeForCharacter(ch);
            }
            ctrl.SetAvatarActive(true, asset);
            ctrl.Expressions.SetManualExpression(requestedExpression);
        }

        public void ApplyToPassportDummy(PlayerCustomizationDummy dummy)
        {
            if (dummy == null) return;

            bool wantVrm = CfgEnabled.Value && CfgReplacePassportDummy.Value;
            VrmAvatarController ctrl = dummy.GetComponent<VrmAvatarController>();

            if (!wantVrm)
            {
                if (ctrl != null && ctrl.IsActive)
                {
                    ctrl.SetAvatarActive(false, null);
                }
                return;
            }

            VrmModelAsset asset = GetOrLoadVrmAsset();
            if (asset == null) return;

            if (ctrl == null)
            {
                ctrl = dummy.gameObject.AddComponent<VrmAvatarController>();
                ctrl.InitializeForDummy(dummy);
            }
            ctrl.SetAvatarActive(true, asset);
            ctrl.Expressions.SetManualExpression(_localManualExpression);
        }

        public void RefreshAllCharacters()
        {
            if (Character.AllCharacters == null) return;
            for (int i = 0; i < Character.AllCharacters.Count; i++)
            {
                ApplyToCharacter(Character.AllCharacters[i]);
            }
        }

        public void RefreshPassportDummies()
        {
            PlayerCustomizationDummy[] dummies = UnityEngine.Object.FindObjectsByType<PlayerCustomizationDummy>(FindObjectsSortMode.None);
            for (int i = 0; i < dummies.Length; i++)
            {
                ApplyToPassportDummy(dummies[i]);
            }
        }

        private void EnsureCjkFont()
        {
            if (_cjkFontInitialized) return;
            _cjkFontInitialized = true;
            try
            {
                _cjkFont = Font.CreateDynamicFontFromOSFont(
                    new string[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei", "PingFang SC", "Noto Sans CJK SC", "Arial" },
                    14);
            }
            catch
            {
                _cjkFont = null;
            }
        }

        private void OnGUI()
        {
            bool hasToast = _toastTimer > 0f && !string.IsNullOrEmpty(_statusToast);
            if (!hasToast && !_guiOpen) return;

            EnsureCjkFont();
            Font prevFont = GUI.skin.font;
            if (_cjkFont != null)
            {
                GUI.skin.font = _cjkFont;
            }

            try
            {
                if (hasToast)
                {
                    GUIStyle toastStyle = new GUIStyle(GUI.skin.box);
                    toastStyle.fontSize = 15;
                    toastStyle.alignment = TextAnchor.MiddleCenter;
                    if (_cjkFont != null) toastStyle.font = _cjkFont;
                    GUI.Box(new Rect(Screen.width * 0.5f - 170f, 24f, 340f, 36f), _statusToast, toastStyle);
                }

                if (_guiOpen)
                {
                    string title = L("VRM Character Menu (", "VRM 角色设置 (") + CfgToggleGuiKey.Value + ")";
                    _guiRect = GUI.Window(778891, _guiRect, DrawTuningWindow, title);
                }
            }
            finally
            {
                GUI.skin.font = prevFont;
            }
        }

        private void DrawTuningWindow(int id)
        {
            _guiScrollPos = GUILayout.BeginScrollView(_guiScrollPos);
            GUILayout.BeginVertical();

            // Language switcher row
            GUILayout.BeginHorizontal();
            GUILayout.Label(L("Language:", "语言 / Language:"));
            bool zh = IsChinese();
            Color savedBg = GUI.backgroundColor;

            GUI.backgroundColor = !zh ? new Color(0.45f, 0.75f, 0.95f, 1f) : savedBg;
            if (GUILayout.Button("English", GUILayout.Width(80f)))
            {
                CfgLanguage.Value = "en";
                Config.Save();
                RefreshAvailableCharacters();
            }

            GUI.backgroundColor = zh ? new Color(0.45f, 0.75f, 0.95f, 1f) : savedBg;
            if (GUILayout.Button("简体中文", GUILayout.Width(80f)))
            {
                CfgLanguage.Value = "zh";
                Config.Save();
                RefreshAvailableCharacters();
            }
            GUI.backgroundColor = savedBg;
            GUILayout.EndHorizontal();

            GUILayout.Space(4f);
            bool en = GUILayout.Toggle(CfgEnabled.Value, L(" Enable VRM Character (", " 启用 VRM 角色模型 (") + CfgToggleModelKey.Value + ")");
            if (en != CfgEnabled.Value)
            {
                CfgEnabled.Value = en;
                PublishLocalPhotonState();
                RefreshAllCharacters();
                RefreshPassportDummies();
            }

            GUILayout.Space(6f);
            GUILayout.Label(L("Character:", "选择角色:"));
            if (_availableCharacters.Count == 0)
            {
                RefreshAvailableCharacters();
            }
            string currentFile = Path.GetFileName(CfgVrmFileName.Value ?? "");
            for (int i = 0; i < _availableCharacters.Count; i += 2)
            {
                GUILayout.BeginHorizontal();
                for (int j = i; j < i + 2 && j < _availableCharacters.Count; j++)
                {
                    CharacterOption opt = _availableCharacters[j];
                    bool isSelected = string.Equals(currentFile, opt.FileName, StringComparison.OrdinalIgnoreCase);
                    Color prevBg = GUI.backgroundColor;
                    if (isSelected)
                    {
                        GUI.backgroundColor = new Color(0.45f, 0.85f, 0.55f, 1f);
                    }
                    string disp = FormatCharacterDisplayName(opt.FileName);
                    string label = isSelected ? ("[x] " + disp) : disp;
                    if (GUILayout.Button(label))
                    {
                        if (!isSelected)
                        {
                            SelectCharacter(opt.FileName);
                        }
                    }
                    GUI.backgroundColor = prevBg;
                }
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6f);
            GUILayout.Label(string.Format(L("Scale: {0:F2}x", "模型缩放: {0:F2}x"), CfgModelScale.Value));
            CfgModelScale.Value = GUILayout.HorizontalSlider(CfgModelScale.Value, 0.6f, 3.0f);

            GUILayout.Label(string.Format(L("Height Offset: {0:F2}m", "高度偏移: {0:F2}m"), CfgHeightOffset.Value));
            CfgHeightOffset.Value = GUILayout.HorizontalSlider(CfgHeightOffset.Value, -0.5f, 0.5f);

            GUILayout.Label(string.Format(L("Brightness: {0:F2}x", "模型亮度: {0:F2}x"), CfgModelBrightness.Value));
            CfgModelBrightness.Value = GUILayout.HorizontalSlider(CfgModelBrightness.Value, 0.25f, 1.30f);

            CfgToonFlatShading.Value = GUILayout.Toggle(CfgToonFlatShading.Value,
                L(" Crisp Anime Flat Shading (No Muddy Shadows)", " 清爽二次元平涂着色（无脏阴影）"));
            CfgEnableOutlines.Value = GUILayout.Toggle(CfgEnableOutlines.Value,
                L(" Anime MToon Ink Outlines", " 二次元 MToon 描边"));
            if (CfgEnableOutlines.Value)
            {
                GUILayout.Label(string.Format(L("Outline Thickness: {0:F2}x", "描边粗细: {0:F2}x"), CfgOutlineScale.Value));
                CfgOutlineScale.Value = GUILayout.HorizontalSlider(CfgOutlineScale.Value, 0.0f, 2.0f);
            }

            CfgAnchorFeetToGround.Value = GUILayout.Toggle(CfgAnchorFeetToGround.Value,
                L(" Anchor Feet to Ground", " 脚部贴地对齐"));
            CfgHideHeadInFirstPerson.Value = GUILayout.Toggle(CfgHideHeadInFirstPerson.Value,
                L(" Hide Head in 1st Person (Shadow Only)", " 第一人称隐藏头部（保留阴影与镜中显示）"));
            CfgHideTorsoInFirstPerson.Value = GUILayout.Toggle(CfgHideTorsoInFirstPerson.Value,
                L(" Hide Torso in 1st Person (Keep Arms & Legs)", " 第一人称隐藏躯干（保留手臂和双腿）"));
            CfgHideLimbsInFirstPerson.Value = GUILayout.Toggle(CfgHideLimbsInFirstPerson.Value,
                L(" Hide Arms & Legs in 1st Person", " 第一人称隐藏手臂和双腿"));
            CfgEnableSpringBones.Value = GUILayout.Toggle(CfgEnableSpringBones.Value,
                L(" Hair / Ribbon Spring Bones", " 头发 / 飘带物理动骨"));
            CfgEnableExpressions.Value = GUILayout.Toggle(CfgEnableExpressions.Value,
                L(" Blink + Voice Lip-Sync + Reactions", " 自动眨眼 + 语音口型 + 状态表情"));

            GUILayout.Space(4f);
            CfgEnableCharacterAudio.Value = GUILayout.Toggle(CfgEnableCharacterAudio.Value,
                L(" Character Voice Audio (Phoebe)", " 角色语音（菲比）"));
            if (CfgEnableCharacterAudio.Value)
            {
                CfgEnableIdleAudio.Value = GUILayout.Toggle(CfgEnableIdleAudio.Value,
                    L(" Idle / Moving Voice Lines", " 待机 / 移动随机语音"));
                GUILayout.Label(string.Format(L("Voice Volume: {0:F2}x", "语音音量: {0:F2}x"), CfgAudioVolume.Value));
                CfgAudioVolume.Value = GUILayout.HorizontalSlider(CfgAudioVolume.Value, 0.0f, 1.5f);
                GUILayout.Label(string.Format(L("Fall Audio Height: {0:F1}m", "坠落语音触发高度: {0:F1}m"), CfgFallAudioMinHeight.Value));
                CfgFallAudioMinHeight.Value = GUILayout.HorizontalSlider(CfgFallAudioMinHeight.Value, 1.5f, 15.0f);
            }

            GUILayout.Space(4f);
            bool sync = GUILayout.Toggle(CfgMultiplayerSync.Value,
                L(" Multiplayer Sync (Friends w/ Mod)", " 联机同步（好友装同款 Mod 可互相看见）"));
            if (sync != CfgMultiplayerSync.Value)
            {
                CfgMultiplayerSync.Value = sync;
                PublishLocalPhotonState();
                RefreshAllCharacters();
            }

            bool all = GUILayout.Toggle(CfgReplaceAllPlayersLocally.Value,
                L(" Replace ALL Players Locally", " 本地将所有玩家替换为当前角色"));
            if (all != CfgReplaceAllPlayersLocally.Value)
            {
                CfgReplaceAllPlayersLocally.Value = all;
                RefreshAllCharacters();
            }

            GUILayout.Space(8f);
            if (Character.localCharacter != null)
            {
                VrmAvatarController ctrl = Character.localCharacter.GetComponent<VrmAvatarController>();
                if (ctrl != null && ctrl.IsActive)
                {
                    string exprLabel = L("Expression: ", "当前表情: ") +
                        FormatExpressionName(ctrl.Expressions.CurrentManualExpressionName) +
                        " (" + CfgCycleExpressionKey.Value + ")";
                    if (GUILayout.Button(exprLabel))
                    {
                        string next = ctrl.Expressions.CycleManualExpression();
                        _localManualExpression = next;
                        PublishLocalPhotonState();
                        RefreshPassportDummies();
                        ShowToast(L("Expression: ", "表情: ") + FormatExpressionName(next));
                    }
                }
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button(L("Reset Defaults", "恢复默认")))
            {
                ResetToDefault(CfgModelScale);
                ResetToDefault(CfgHeightOffset);
                ResetToDefault(CfgModelBrightness);
                ResetToDefault(CfgToonFlatShading);
                ResetToDefault(CfgEnableOutlines);
                ResetToDefault(CfgOutlineScale);
                ResetToDefault(CfgEnableCharacterAudio);
                ResetToDefault(CfgEnableIdleAudio);
                ResetToDefault(CfgAudioVolume);
                ResetToDefault(CfgFallAudioMinHeight);
            }
            if (GUILayout.Button(L("Close", "关闭")))
            {
                SetGuiOpen(false);
            }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUILayout.EndScrollView();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        // --- Photon IInRoomCallbacks ---
        public void OnPlayerEnteredRoom(Photon.Realtime.Player newPlayer)
        {
            // Our custom property already reaches the new player; just re-check their avatar soon.
            _nextSyncCheckTime = Time.unscaledTime + 0.5f;
        }

        public void OnPlayerLeftRoom(Photon.Realtime.Player otherPlayer) { }
        public void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged) { }
        public void OnMasterClientSwitched(Photon.Realtime.Player newMasterClient) { }

        public void OnPlayerPropertiesUpdate(Photon.Realtime.Player targetPlayer, Hashtable changedProps)
        {
            if (changedProps != null && changedProps.ContainsKey(PhotonPropKey))
            {
                RefreshAllCharacters();
            }
        }

        // --- Photon IMatchmakingCallbacks ---
        public void OnJoinedRoom()
        {
            PublishLocalPhotonState();
            _nextSyncCheckTime = Time.unscaledTime + 0.5f;
        }

        public void OnCreatedRoom() { }
        public void OnCreateRoomFailed(short returnCode, string message) { }
        public void OnFriendListUpdate(List<FriendInfo> friendList) { }
        public void OnJoinRandomFailed(short returnCode, string message) { }
        public void OnJoinRoomFailed(short returnCode, string message) { }
        public void OnLeftRoom() { }
    }

    [HarmonyPatch]
    internal static class PeakVrmPatches
    {
        [HarmonyPostfix]
        [HarmonyPatch(typeof(Character), "Start")]
        private static void Character_Start_Postfix(Character __instance)
        {
            if (Plugin.Instance != null)
            {
                Plugin.Instance.PublishLocalPhotonState();
                Plugin.Instance.ApplyToCharacter(__instance);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CharacterCustomization), "ShowAllRenderers")]
        private static void CharacterCustomization_ShowAllRenderers_Postfix(CharacterCustomization __instance)
        {
            ReEnforceHidden(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CharacterCustomization), "ShowHuman")]
        private static void CharacterCustomization_ShowHuman_Postfix(CharacterCustomization __instance)
        {
            ReEnforceHidden(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(CharacterCustomization), "OnPlayerDataChange")]
        private static void CharacterCustomization_OnPlayerDataChange_Postfix(CharacterCustomization __instance)
        {
            ReEnforceHidden(__instance);
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(HideTheBody), "Toggle")]
        private static void HideTheBody_Toggle_Postfix(HideTheBody __instance)
        {
            if (__instance == null) return;
            VrmAvatarController ctrl = __instance.GetComponentInParent<VrmAvatarController>();
            if (ctrl != null)
            {
                ctrl.EnforceVanillaHidden();
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerCustomizationDummy), "OnEnable")]
        private static void PlayerCustomizationDummy_OnEnable_Postfix(PlayerCustomizationDummy __instance)
        {
            if (Plugin.Instance != null)
            {
                Plugin.Instance.ApplyToPassportDummy(__instance);
            }
        }

        [HarmonyPostfix]
        [HarmonyPatch(typeof(PlayerCustomizationDummy), "UpdateDummy")]
        private static void PlayerCustomizationDummy_UpdateDummy_Postfix(PlayerCustomizationDummy __instance)
        {
            if (__instance == null) return;
            VrmAvatarController ctrl = __instance.GetComponentInParent<VrmAvatarController>();
            if (ctrl != null)
            {
                ctrl.EnforceVanillaHidden();
            }
        }

        private static void ReEnforceHidden(CharacterCustomization cc)
        {
            if (cc == null) return;
            VrmAvatarController ctrl = cc.GetComponentInParent<VrmAvatarController>();
            if (ctrl != null)
            {
                ctrl.EnforceVanillaHidden();
            }
        }
    }
}
