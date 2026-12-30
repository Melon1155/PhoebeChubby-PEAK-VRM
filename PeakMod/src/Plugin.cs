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
    public class Plugin : BaseUnityPlugin, IInRoomCallbacks, IMatchmakingCallbacks
    {
        public const string PluginGuid = "com.nazhivka.peak.phoebechubby";
        public const string PluginName = "PhoebeChubby VRM Character";
        public const string PluginVersion = "1.0.0";
        private const string PhotonPropKey = "PhoebeChubbyVRM";

        public static Plugin Instance;
        public static ManualLogSource Log;

        public static ConfigEntry<bool> CfgEnabled;
        public static ConfigEntry<string> CfgVrmFileName;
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
        public static ConfigEntry<bool> CfgHandsOnHipsWhenIdle;
        public static ConfigEntry<bool> CfgMultiplayerSync;
        public static ConfigEntry<bool> CfgReplaceAllPlayersLocally;
        public static ConfigEntry<bool> CfgReplacePassportDummy;
        public static ConfigEntry<string> CfgToggleModelKey;
        public static ConfigEntry<string> CfgCycleExpressionKey;
        public static ConfigEntry<string> CfgToggleGuiKey;

        private Harmony _harmony;
        private VrmModelAsset _loadedAsset;
        private float _nextSyncCheckTime;
        private bool _guiOpen;
        private Rect _guiRect = new Rect(24f, 24f, 340f, 565f);
        private string _statusToast = "";
        private float _toastTimer;

        private void Awake()
        {
            Instance = this;
            Log = Logger;

            BindConfigs();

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
                "Enable the PhoebeChubby VRM character model for your scout.");
            CfgVrmFileName = Config.Bind("General", "VrmFileName", "菲比啾比.vrm",
                "VRM filename inside this plugin folder (or an absolute path to any VRM 1.0 / 0.x file).");

            CfgModelScale = Config.Bind("Appearance", "ModelScale", 2.2f,
                "Uniform scale multiplier for the VRM character (fixed default 2.2x).");
            CfgHeightOffset = Config.Bind("Appearance", "HeightOffset", 0.0f,
                "Vertical offset in meters to fine-tune foot placement.");
            CfgModelBrightness = Config.Bind("Appearance", "ModelBrightness", 0.50f,
                "Albedo brightness multiplier so anime VRM textures look crisp without bloom blowout (fixed default 0.50x).");
            CfgToonFlatShading = Config.Bind("Appearance", "ToonFlatShading", true,
                "Use crisp flat anime Toon shading (matches 2D illustration style without muddy PBR shadows).");
            CfgEnableOutlines = Config.Bind("Appearance", "EnableOutlines", true,
                "Render MToon dark ink outlines around the character using the VRM's built-in outline settings & masks.");
            CfgOutlineScale = Config.Bind("Appearance", "OutlineThickness", 0.85f,
                "Multiplier for MToon outline thickness (0.0 to 2.0).");
            CfgAnchorFeetToGround = Config.Bind("Appearance", "AnchorFeetToGround", true,
                "Shift chibi hips down when upright so feet plant on the ground instead of floating.");

            CfgHideHeadInFirstPerson = Config.Bind("FirstPerson", "HideHeadInFirstPerson", true,
                "Render head/hair/hat as ShadowsOnly in first-person so they never block your camera (still visible in mirrors).");
            CfgHideTorsoInFirstPerson = Config.Bind("FirstPerson", "HideTorsoInFirstPerson", true,
                "Render main torso/collar/ribbons as ShadowsOnly in first-person so only arms and legs are visible (still visible in mirrors).");
            CfgHideLimbsInFirstPerson = Config.Bind("FirstPerson", "HideLimbsInFirstPerson", false,
                "Also hide arms and legs in first-person (off by default so you can see Phoebe's arms and legs).");

            CfgEnableSpringBones = Config.Bind("Animation", "EnableSpringBones", true,
                "Simulate VRM 1.0 hair and ribbon spring-bone physics.");
            CfgEnableExpressions = Config.Bind("Animation", "EnableExpressions", true,
                "Enable automatic blinking, voice chat lip-sync, and gameplay facial reactions.");
            CfgHandsOnHipsWhenIdle = Config.Bind("Animation", "HandsOnHipsWhenIdle", true,
                "Put Phoebe's hands on her hips when standing stationary (empty-handed).");

            CfgMultiplayerSync = Config.Bind("Multiplayer", "MultiplayerSync", true,
                "Sync your VRM state via Photon CustomProperties so friends with this mod see Phoebe too.");
            CfgReplaceAllPlayersLocally = Config.Bind("Multiplayer", "ReplaceAllPlayersLocally", false,
                "Force every player scout to appear as Phoebe on your screen.");
            CfgReplacePassportDummy = Config.Bind("Appearance", "ReplacePassportDummy", true,
                "Also show Phoebe in the Passport customization preview.");

            CfgToggleModelKey = Config.Bind("Hotkeys", "ToggleModelKey", "F8",
                "Key to toggle the VRM character on/off.");
            CfgCycleExpressionKey = Config.Bind("Hotkeys", "CycleExpressionKey", "F7",
                "Key to cycle facial expressions (Auto, 菲八, happy, angry, sad, relaxed, surprised).");
            CfgToggleGuiKey = Config.Bind("Hotkeys", "ToggleGuiKey", "F9",
                "Key to toggle the in-game VRM tuning panel.");
        }

        public VrmModelAsset GetOrLoadVrmAsset()
        {
            if (_loadedAsset != null) return _loadedAsset;

            string rawPath = CfgVrmFileName.Value;
            string resolved = ResolveVrmPath(rawPath);
            if (string.IsNullOrEmpty(resolved))
            {
                Log.LogError("[PhoebeChubby] Could not locate VRM file '" + rawPath + "'. Place 菲比啾比.vrm next to PhoebeChubbyPeakMod.dll.");
                return null;
            }

            _loadedAsset = VrmLoader.LoadAsset(resolved);
            return _loadedAsset;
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

            if (Directory.Exists(pluginDir))
            {
                string[] vrms = Directory.GetFiles(pluginDir, "*.vrm", SearchOption.AllDirectories);
                if (vrms.Length > 0) return vrms[0];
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
                ShowToast("Phoebe VRM: " + (CfgEnabled.Value ? "ON" : "OFF"));
            }

            if (WasKeyPressed(kb, CfgCycleExpressionKey.Value))
            {
                if (Character.localCharacter != null)
                {
                    VrmAvatarController ctrl = Character.localCharacter.GetComponent<VrmAvatarController>();
                    if (ctrl != null && ctrl.IsActive)
                    {
                        string expr = ctrl.Expressions.CycleManualExpression();
                        ShowToast("Expression: " + expr);
                    }
                }
            }

            if (WasKeyPressed(kb, CfgToggleGuiKey.Value))
            {
                _guiOpen = !_guiOpen;
            }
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
            if (!CfgMultiplayerSync.Value) return;
            if (!PhotonNetwork.InRoom || PhotonNetwork.LocalPlayer == null) return;

            Hashtable props = new Hashtable();
            props[PhotonPropKey] = CfgEnabled.Value ? "1" : "0";
            PhotonNetwork.LocalPlayer.SetCustomProperties(props, null, null);
        }

        public bool ShouldCharacterUseVrm(Character ch)
        {
            if (ch == null || ch.isBot || ch.isScoutmaster) return false;
            if (CfgReplaceAllPlayersLocally.Value) return CfgEnabled.Value;

            if (ch.IsLocal)
            {
                return CfgEnabled.Value;
            }

            if (!CfgMultiplayerSync.Value) return false;

            PhotonView pv = ch.refs != null ? ch.refs.view : ch.photonView;
            if (pv != null && pv.Owner != null && pv.Owner.CustomProperties != null)
            {
                object val;
                if (pv.Owner.CustomProperties.TryGetValue(PhotonPropKey, out val) && val != null)
                {
                    return string.Equals(val.ToString(), "1", StringComparison.Ordinal);
                }
            }
            return false;
        }

        public void ApplyToCharacter(Character ch)
        {
            if (ch == null || ch.isBot || ch.isScoutmaster) return;

            bool wantVrm = ShouldCharacterUseVrm(ch);
            VrmAvatarController ctrl = ch.GetComponent<VrmAvatarController>();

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
                ctrl = ch.gameObject.AddComponent<VrmAvatarController>();
                ctrl.InitializeForCharacter(ch);
            }
            ctrl.SetAvatarActive(true, asset);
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

        private void OnGUI()
        {
            if (_toastTimer > 0f && !string.IsNullOrEmpty(_statusToast))
            {
                GUIStyle toastStyle = new GUIStyle(GUI.skin.box);
                toastStyle.fontSize = 15;
                toastStyle.alignment = TextAnchor.MiddleCenter;
                GUI.Box(new Rect(Screen.width * 0.5f - 150f, 24f, 300f, 34f), _statusToast, toastStyle);
            }

            if (!_guiOpen) return;
            _guiRect = GUI.Window(778891, _guiRect, DrawTuningWindow, "PhoebeChubby VRM (" + CfgToggleGuiKey.Value + ")");
        }

        private void DrawTuningWindow(int id)
        {
            GUILayout.BeginVertical();

            bool en = GUILayout.Toggle(CfgEnabled.Value, " Enable Phoebe VRM (" + CfgToggleModelKey.Value + ")");
            if (en != CfgEnabled.Value)
            {
                CfgEnabled.Value = en;
                PublishLocalPhotonState();
                RefreshAllCharacters();
                RefreshPassportDummies();
            }

            GUILayout.Space(6f);
            GUILayout.Label(string.Format("Scale: {0:F2}x", CfgModelScale.Value));
            CfgModelScale.Value = GUILayout.HorizontalSlider(CfgModelScale.Value, 0.6f, 3.0f);

            GUILayout.Label(string.Format("Height Offset: {0:F2}m", CfgHeightOffset.Value));
            CfgHeightOffset.Value = GUILayout.HorizontalSlider(CfgHeightOffset.Value, -0.5f, 0.5f);

            GUILayout.Label(string.Format("Brightness: {0:F2}x", CfgModelBrightness.Value));
            CfgModelBrightness.Value = GUILayout.HorizontalSlider(CfgModelBrightness.Value, 0.25f, 1.30f);

            CfgToonFlatShading.Value = GUILayout.Toggle(CfgToonFlatShading.Value, " Crisp Anime Flat Shading (No Muddy Shadows)");
            CfgEnableOutlines.Value = GUILayout.Toggle(CfgEnableOutlines.Value, " Anime MToon Ink Outlines");
            if (CfgEnableOutlines.Value)
            {
                GUILayout.Label(string.Format("Outline Thickness: {0:F2}x", CfgOutlineScale.Value));
                CfgOutlineScale.Value = GUILayout.HorizontalSlider(CfgOutlineScale.Value, 0.0f, 2.0f);
            }

            CfgAnchorFeetToGround.Value = GUILayout.Toggle(CfgAnchorFeetToGround.Value, " Anchor Feet to Ground");
            CfgHideHeadInFirstPerson.Value = GUILayout.Toggle(CfgHideHeadInFirstPerson.Value, " Hide Head in 1st Person (Shadow Only)");
            CfgHideTorsoInFirstPerson.Value = GUILayout.Toggle(CfgHideTorsoInFirstPerson.Value, " Hide Torso in 1st Person (Keep Arms & Legs)");
            CfgHideLimbsInFirstPerson.Value = GUILayout.Toggle(CfgHideLimbsInFirstPerson.Value, " Hide Arms & Legs in 1st Person");
            CfgEnableSpringBones.Value = GUILayout.Toggle(CfgEnableSpringBones.Value, " Hair / Ribbon Spring Bones");
            CfgEnableExpressions.Value = GUILayout.Toggle(CfgEnableExpressions.Value, " Blink + Voice Lip-Sync + Reactions");
            CfgHandsOnHipsWhenIdle.Value = GUILayout.Toggle(CfgHandsOnHipsWhenIdle.Value, " Hands on Hips When Stationary");

            bool sync = GUILayout.Toggle(CfgMultiplayerSync.Value, " Multiplayer Sync (Friends w/ Mod)");
            if (sync != CfgMultiplayerSync.Value)
            {
                CfgMultiplayerSync.Value = sync;
                PublishLocalPhotonState();
                RefreshAllCharacters();
            }

            bool all = GUILayout.Toggle(CfgReplaceAllPlayersLocally.Value, " Replace ALL Players Locally");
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
                    if (GUILayout.Button("Expression: " + ctrl.Expressions.CurrentManualExpressionName + " (" + CfgCycleExpressionKey.Value + ")"))
                    {
                        ctrl.Expressions.CycleManualExpression();
                    }
                }
            }

            GUILayout.Space(4f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("Reset Defaults"))
            {
                CfgModelScale.Value = 2.2f;
                CfgHeightOffset.Value = 0.0f;
                CfgModelBrightness.Value = 0.50f;
                CfgToonFlatShading.Value = true;
                CfgEnableOutlines.Value = true;
                CfgOutlineScale.Value = 0.85f;
            }
            if (GUILayout.Button("Close"))
            {
                _guiOpen = false;
            }
            GUILayout.EndHorizontal();

            GUILayout.EndVertical();
            GUI.DragWindow(new Rect(0f, 0f, 10000f, 24f));
        }

        // --- Photon IInRoomCallbacks ---
        public void OnPlayerEnteredRoom(Photon.Realtime.Player newPlayer)
        {
            PublishLocalPhotonState();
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
