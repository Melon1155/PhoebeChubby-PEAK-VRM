using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhoebeChubbyPeakMod
{
    /// <summary>
    /// Attaches a loaded VRM avatar onto a PEAK Character (or Passport PlayerCustomizationDummy),
    /// calibrates exact bind-pose rotation offsets from PEAK's SkinnedMeshRenderer (scale-safe for FBX 0.01x/100x),
    /// retargets humanoid bones every LateUpdate, handles per-camera first-person ShadowsOnly (so mirrors show the head!),
    /// copies Unity layers (so Passport dummyCamera renders Phoebe!), and drives spring bones + facial expressions.
    /// </summary>
    [DefaultExecutionOrder(500)]
    public class VrmAvatarController : MonoBehaviour
    {
        private static readonly FieldInfo GodCamField = typeof(MainCameraMovement).GetField(
            "isGodCam", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static bool IsGodCamActive(MainCameraMovement mcm)
        {
            if (mcm == null || GodCamField == null) return false;
            try { return (bool)GodCamField.GetValue(mcm); }
            catch { return false; }
        }

        private class BoneMapping
        {
            public string VrmBoneName;
            public Transform VrmBone;
            public Transform PeakBone;
            public Quaternion RotationOffset;
            public bool IsHip;
        }

        private Character _character;
        private PlayerCustomizationDummy _dummy;
        private CustomizationRefs _custRefs;
        private SkinnedMeshRenderer _peakMainRenderer;

        private VrmInstance _vrm;
        private readonly List<BoneMapping> _mappings = new List<BoneMapping>();
        private readonly VrmSpringBoneSolver _springSolver = new VrmSpringBoneSolver();
        private readonly VrmExpressionController _exprController = new VrmExpressionController();

        private bool _active;
        private bool _calibrated;
        private float _peakLegLength;
        private Vector3 _peakHipBindDownLocal;
        private float _lastAppliedScale;
        private float _lastAppliedOutlineScale = -1f;
        private bool _lastAppliedToonFlat;
        private bool _toonModeInitialized;
        private int _lastAppliedLayer = -1;
        private bool _shouldHideHeadForMainCam;
        private bool _shouldHideTorsoForMainCam;
        private bool _shouldHideLimbsForMainCam;
        private bool _cameraHooked;
        private bool _shadowStateApplied;
        private bool _lastAppliedOutlinesOn;

        private readonly List<Renderer> _hatRendererBuffer = new List<Renderer>();

        // Character voice audio state (Phoebe only for now)
        private AudioSource _voiceAudioSource;
        private AudioEchoFilter _voiceEchoFilter;
        private AudioReverbFilter _voiceReverbFilter;
        private bool _isFallScreamActive;
        private float _fallScreamElapsed;
        private float _fallScreamStartPitch = 1.0f;
        private float _fallScreamEndTime;
        private int _fallClipsPlayedThisFall;
        private float _airPeakY;
        private bool _wasAirborne;
        private float _nextFallAudioTime;
        private float _nextIdleAudioTime;
        private float _lastAudioHipY;
        private bool _hasLastAudioHipY;
        private int _lastIdleClipIndex = -1;
        private int _lastFallClipIndex = -1;

        private readonly Dictionary<Renderer, bool> _savedVanillaStates = new Dictionary<Renderer, bool>();
        private bool _vanillaHidden;

        public bool IsActive { get { return _active; } }
        public VrmExpressionController Expressions { get { return _exprController; } }

        public void InitializeForCharacter(Character character)
        {
            _character = character;
            _dummy = null;
            if (character != null && character.refs != null)
            {
                _peakMainRenderer = character.refs.mainRenderer;
                if (character.refs.customization != null)
                {
                    _custRefs = character.refs.customization.refs;
                    if (_peakMainRenderer == null && _custRefs != null)
                    {
                        _peakMainRenderer = _custRefs.mainRenderer;
                    }
                }
            }
        }

        public void InitializeForDummy(PlayerCustomizationDummy dummy)
        {
            _dummy = dummy;
            _character = null;
            if (dummy != null && dummy.refs != null)
            {
                _custRefs = dummy.refs;
                _peakMainRenderer = dummy.refs.mainRenderer;
            }
        }

        public void SetAvatarActive(bool active, VrmModelAsset asset)
        {
            if (active && asset == null) active = false;

            if (!active)
            {
                _active = false;
                UnhookCameraRendering();
                StopCharacterAudio();
                if (_vrm != null && _vrm.RootObject != null)
                {
                    _vrm.RootObject.SetActive(false);
                }
                RestoreVanillaRenderers();
                return;
            }

            // Periodic refresh of an avatar that's already showing: only make sure the vanilla
            // scout stays hidden. Layer sync, camera hooks and calibration are handled in LateUpdate.
            if (_active && _vrm != null && _vrm.Asset == asset)
            {
                HideVanillaRenderers();
                return;
            }

            if (_vrm == null || _vrm.Asset != asset)
            {
                DestroyVrmInstance();
                _vrm = VrmLoader.Instantiate(asset, null);
                if (_vrm == null) return;

                _calibrated = false;
                _lastAppliedScale = -1f;
                _lastAppliedOutlineScale = Plugin.CfgOutlineScale != null ? Plugin.CfgOutlineScale.Value : 0.85f;
                _lastAppliedToonFlat = Plugin.CfgToonFlatShading == null || Plugin.CfgToonFlatShading.Value;
                _toonModeInitialized = true;
                _lastAppliedLayer = -1;
                _shadowStateApplied = false;
                ApplyScale(Plugin.CfgModelScale.Value);
                SyncLayerFromTarget();
                _springSolver.Initialize(_vrm);
                _exprController.Initialize(_vrm);
                SetupVoiceAudioSource();
                ResetAudioTracking();
            }

            _active = true;
            _shadowStateApplied = false;
            if (_vrm.RootObject != null)
            {
                _vrm.RootObject.SetActive(true);
            }
            SyncLayerFromTarget();
            HideVanillaRenderers();

            if (!_calibrated)
            {
                TryCalibrateBones();
            }
        }

        public void EnforceVanillaHidden()
        {
            if (!_active) return;
            if (_character != null && _character.IsGhost) return;
            HideVanillaRenderers();
        }

        private void HookCameraRendering()
        {
            if (_cameraHooked) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering += OnEndCameraRendering;
            _cameraHooked = true;
        }

        private void UnhookCameraRendering()
        {
            if (!_cameraHooked) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
            RenderPipelineManager.endCameraRendering -= OnEndCameraRendering;
            _cameraHooked = false;
        }

        private void OnBeginCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (!_active || _vrm == null || _vrm.RootObject == null || !_vrm.RootObject.activeInHierarchy)
            {
                return;
            }

            bool outlinesOn = Plugin.CfgEnableOutlines == null || Plugin.CfgEnableOutlines.Value;
            if (!_shouldHideHeadForMainCam && !_shouldHideTorsoForMainCam && !_shouldHideLimbsForMainCam)
            {
                ApplyShadowModes(ShadowCastingMode.On, ShadowCastingMode.On, ShadowCastingMode.On, false, outlinesOn, outlinesOn, outlinesOn);
                return;
            }

            bool isMainFpCam = false;
            if (cam != null)
            {
                if (MainCamera.instance != null)
                {
                    isMainFpCam = (cam.transform == MainCamera.instance.transform);
                }
                else
                {
                    isMainFpCam = (cam == Camera.main);
                }
            }

            // Hide head & main torso ONLY for the main first-person camera (keep arms & legs visible!).
            // Mirror cameras and any other secondary cameras render ShadowCastingMode.On so full Phoebe shows in mirrors!
            bool hideHeadNow = isMainFpCam && _shouldHideHeadForMainCam;
            bool hideTorsoNow = isMainFpCam && _shouldHideTorsoForMainCam;
            bool hideLimbsNow = isMainFpCam && _shouldHideLimbsForMainCam;

            ShadowCastingMode headMode = hideHeadNow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            ShadowCastingMode torsoMode = hideTorsoNow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;
            ShadowCastingMode limbsMode = hideLimbsNow ? ShadowCastingMode.ShadowsOnly : ShadowCastingMode.On;

            bool showCaps = isMainFpCam && _shouldHideTorsoForMainCam && !_shouldHideLimbsForMainCam;
            ApplyShadowModes(
                headMode, torsoMode, limbsMode, showCaps,
                outlinesOn && !hideHeadNow,
                outlinesOn && !hideTorsoNow,
                outlinesOn && !hideLimbsNow);
        }

        private void OnEndCameraRendering(ScriptableRenderContext context, Camera cam)
        {
            if (!_active || _vrm == null) return;
            bool outlinesOn = Plugin.CfgEnableOutlines == null || Plugin.CfgEnableOutlines.Value;
            if (_shouldHideHeadForMainCam || _shouldHideTorsoForMainCam || _shouldHideLimbsForMainCam)
            {
                ApplyShadowModes(ShadowCastingMode.On, ShadowCastingMode.On, ShadowCastingMode.On, false, outlinesOn, outlinesOn, outlinesOn);
            }
        }

        private void ApplyShadowModes(
            ShadowCastingMode headMode,
            ShadowCastingMode torsoMode,
            ShadowCastingMode limbsMode,
            bool showCaps,
            bool headOutlines,
            bool torsoOutlines,
            bool limbOutlines)
        {
            for (int i = 0; i < _vrm.HeadRenderers.Count; i++)
            {
                SkinnedMeshRenderer r = _vrm.HeadRenderers[i];
                if (r != null && r.shadowCastingMode != headMode)
                    r.shadowCastingMode = headMode;
            }

            for (int i = 0; i < _vrm.TorsoRenderers.Count; i++)
            {
                SkinnedMeshRenderer r = _vrm.TorsoRenderers[i];
                if (r != null && r.shadowCastingMode != torsoMode)
                    r.shadowCastingMode = torsoMode;
            }

            for (int i = 0; i < _vrm.LimbRenderers.Count; i++)
            {
                SkinnedMeshRenderer r = _vrm.LimbRenderers[i];
                if (r != null && r.shadowCastingMode != limbsMode)
                    r.shadowCastingMode = limbsMode;
            }

            if (_vrm.LimbCapRenderers != null)
            {
                for (int i = 0; i < _vrm.LimbCapRenderers.Count; i++)
                {
                    SkinnedMeshRenderer r = _vrm.LimbCapRenderers[i];
                    if (r != null && r.enabled != showCaps)
                        r.enabled = showCaps;
                }
            }

            SetRenderersEnabled(_vrm.HeadOutlineRenderers, headOutlines);
            SetRenderersEnabled(_vrm.TorsoOutlineRenderers, torsoOutlines);
            SetRenderersEnabled(_vrm.LimbOutlineRenderers, limbOutlines);
        }

        private static void SetRenderersEnabled(List<SkinnedMeshRenderer> list, bool enabled)
        {
            if (list == null) return;
            for (int i = 0; i < list.Count; i++)
            {
                SkinnedMeshRenderer r = list[i];
                if (r != null && r.enabled != enabled)
                    r.enabled = enabled;
            }
        }

        private void SyncLayerFromTarget()
        {
            if (_vrm == null || _vrm.RootObject == null) return;

            int targetLayer = gameObject.layer;
            if (_peakMainRenderer != null)
            {
                targetLayer = _peakMainRenderer.gameObject.layer;
            }

            if (targetLayer != _lastAppliedLayer)
            {
                SetLayerRecursive(_vrm.RootObject, targetLayer);
                _lastAppliedLayer = targetLayer;
            }
        }

        private static void SetLayerRecursive(GameObject go, int layer)
        {
            if (go == null) return;
            go.layer = layer;
            Transform t = go.transform;
            int count = t.childCount;
            for (int i = 0; i < count; i++)
            {
                SetLayerRecursive(t.GetChild(i).gameObject, layer);
            }
        }

        private void ApplyScale(float scale)
        {
            if (_vrm == null || _vrm.RootObject == null) return;
            float s = Mathf.Clamp(scale, 0.25f, 4.0f);
            if (Mathf.Abs(s - _lastAppliedScale) < 0.0005f) return;
            _vrm.RootObject.transform.localScale = Vector3.one * s;
            _lastAppliedScale = s;
        }

        private void HideVanillaRenderers()
        {
            if (_custRefs == null && _character != null && _character.refs != null && _character.refs.customization != null)
            {
                _custRefs = _character.refs.customization.refs;
            }

            if (_custRefs != null)
            {
                if (_custRefs.AllRenderers != null)
                {
                    for (int i = 0; i < _custRefs.AllRenderers.Length; i++)
                        HideSingleRenderer(_custRefs.AllRenderers[i]);
                }
                HideSingleRenderer(_custRefs.mainRenderer);
                HideSingleRenderer(_custRefs.mainRendererShadow);
                HideSingleRenderer(_custRefs.headShadow);
                HideSingleRenderer(_custRefs.shorts);
                HideSingleRenderer(_custRefs.skirt);
                HideSingleRenderer(_custRefs.shortsShadow);
                HideSingleRenderer(_custRefs.skirtShadow);
                HideSingleRenderer(_custRefs.sashRenderer);
                HideSingleRenderer(_custRefs.medalRenderer);
                HideSingleRenderer(_custRefs.mouthRenderer);
                HideSingleRenderer(_custRefs.accessoryRenderer);
                HideSingleRenderer(_custRefs.blindRenderer);

                if (_custRefs.EyeRenderers != null)
                {
                    for (int i = 0; i < _custRefs.EyeRenderers.Length; i++)
                        HideSingleRenderer(_custRefs.EyeRenderers[i]);
                }
                if (_custRefs.PlayerRenderers != null)
                {
                    for (int i = 0; i < _custRefs.PlayerRenderers.Length; i++)
                        HideSingleRenderer(_custRefs.PlayerRenderers[i]);
                }
                if (_custRefs.playerHats != null)
                {
                    for (int i = 0; i < _custRefs.playerHats.Length; i++)
                        HideSingleRenderer(_custRefs.playerHats[i]);
                }
                if (_custRefs.hatTransform != null)
                {
                    _custRefs.hatTransform.GetComponentsInChildren<Renderer>(true, _hatRendererBuffer);
                    for (int i = 0; i < _hatRendererBuffer.Count; i++)
                        HideSingleRenderer(_hatRendererBuffer[i]);
                    _hatRendererBuffer.Clear();
                }
            }

            if (_peakMainRenderer != null)
            {
                HideSingleRenderer(_peakMainRenderer);
            }
            _vanillaHidden = true;
        }

        private void HideSingleRenderer(Renderer r)
        {
            if (r == null) return;
            if (!_savedVanillaStates.ContainsKey(r))
            {
                _savedVanillaStates[r] = r.enabled;
            }
            if (r.enabled)
            {
                r.enabled = false;
            }
        }

        private void RestoreVanillaRenderers()
        {
            if (!_vanillaHidden) return;
            foreach (KeyValuePair<Renderer, bool> kvp in _savedVanillaStates)
            {
                if (kvp.Key != null)
                {
                    kvp.Key.enabled = kvp.Value;
                }
            }
            _savedVanillaStates.Clear();
            _vanillaHidden = false;
        }

        private bool TryCalibrateBones()
        {
            _mappings.Clear();
            if (_vrm == null) return false;

            if (_peakMainRenderer == null && _custRefs != null)
            {
                _peakMainRenderer = _custRefs.mainRenderer;
            }

            Dictionary<Transform, Matrix4x4> bindWorldByTransform = new Dictionary<Transform, Matrix4x4>();
            Dictionary<string, Transform> peakBoneByName = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);

            if (_peakMainRenderer != null && _peakMainRenderer.sharedMesh != null && _peakMainRenderer.bones != null)
            {
                Transform[] bones = _peakMainRenderer.bones;
                Matrix4x4[] bindposes = _peakMainRenderer.sharedMesh.bindposes;
                int len = Math.Min(bones.Length, bindposes.Length);
                for (int i = 0; i < len; i++)
                {
                    Transform bt = bones[i];
                    if (bt == null) continue;
                    bindWorldByTransform[bt] = bindposes[i].inverse;
                    if (!peakBoneByName.ContainsKey(bt.name))
                    {
                        peakBoneByName[bt.name] = bt;
                    }
                }
            }

            Dictionary<BodypartType, Transform> peakBones = new Dictionary<BodypartType, Transform>();

            if (_character != null && _character.refs != null && _character.refs.ragdoll != null && _character.refs.ragdoll.partDict != null)
            {
                foreach (KeyValuePair<BodypartType, Bodypart> kvp in _character.refs.ragdoll.partDict)
                {
                    if (kvp.Value == null || kvp.Value.transform == null) continue;
                    Transform t = kvp.Value.transform;
                    // Prefer the exact SkinnedMeshRenderer bone transform so bindpose and runtime transform are 1:1
                    if (!bindWorldByTransform.ContainsKey(t))
                    {
                        Transform matched;
                        if (peakBoneByName.TryGetValue(t.name, out matched) && matched != null)
                        {
                            t = matched;
                        }
                    }
                    peakBones[kvp.Key] = t;
                }
            }

            // Fill any remaining parts (e.g. Shoulder_L/R, Neck, Mouth, Toe_L, or all bones on PassportDummy)
            ResolveMissingBonesByName(peakBones, peakBoneByName);

            if (!peakBones.ContainsKey(BodypartType.Hip))
            {
                return false;
            }

            Transform hipT = peakBones[BodypartType.Hip];
            Transform headT; peakBones.TryGetValue(BodypartType.Head, out headT);
            Transform armLT; peakBones.TryGetValue(BodypartType.Arm_L, out armLT);
            Transform armRT; peakBones.TryGetValue(BodypartType.Arm_R, out armRT);
            Transform legLT; peakBones.TryGetValue(BodypartType.Leg_L, out legLT);
            Transform legRT; peakBones.TryGetValue(BodypartType.Leg_R, out legRT);
            Transform footLT; peakBones.TryGetValue(BodypartType.Foot_L, out footLT);
            Transform footRT; peakBones.TryGetValue(BodypartType.Foot_R, out footRT);
            Transform toeLT; peakBones.TryGetValue(BodypartType.Toe_L, out toeLT);
            Transform mouthT; peakBones.TryGetValue(BodypartType.Mouth, out mouthT);

            Matrix4x4 hipBind = GetPeakBindMatrix(hipT, bindWorldByTransform);
            Vector3 hipBindPos = hipBind.GetColumn(3);
            Quaternion hipBindRot = ExtractOrthonormalRotation(hipBind);

            // Use tiny threshold (1e-10f) because Blender/FBX bindposes often use 0.01x scale!
            Vector3 upVec = Vector3.up;
            if (headT != null)
            {
                Vector3 headBindPos = GetPeakBindMatrix(headT, bindWorldByTransform).GetColumn(3);
                Vector3 diff = headBindPos - hipBindPos;
                if (diff.sqrMagnitude > 1e-10f) upVec = diff.normalized;
            }

            Vector3 rightVec = Vector3.right;
            if (armLT != null && armRT != null)
            {
                Vector3 lPos = GetPeakBindMatrix(armLT, bindWorldByTransform).GetColumn(3);
                Vector3 rPos = GetPeakBindMatrix(armRT, bindWorldByTransform).GetColumn(3);
                Vector3 diff = rPos - lPos;
                diff = diff - Vector3.Dot(diff, upVec) * upVec;
                if (diff.sqrMagnitude > 1e-10f) rightVec = diff.normalized;
            }
            else if (legLT != null && legRT != null)
            {
                Vector3 lPos = GetPeakBindMatrix(legLT, bindWorldByTransform).GetColumn(3);
                Vector3 rPos = GetPeakBindMatrix(legRT, bindWorldByTransform).GetColumn(3);
                Vector3 diff = rPos - lPos;
                diff = diff - Vector3.Dot(diff, upVec) * upVec;
                if (diff.sqrMagnitude > 1e-10f) rightVec = diff.normalized;
            }

            // Left-handed Unity: Cross(Right, Up) = Forward (+Z)
            Vector3 fwdVec = Vector3.Cross(rightVec, upVec);
            if (fwdVec.sqrMagnitude < 1e-10f) fwdVec = Vector3.forward;
            fwdVec.Normalize();

            // Verify forward sign against Mouth (in front of Head) or Toe_L (in front of Foot_L)
            bool fwdVerified = false;
            if (headT != null && mouthT != null)
            {
                Vector3 headP = GetPeakBindMatrix(headT, bindWorldByTransform).GetColumn(3);
                Vector3 mouthP = GetPeakBindMatrix(mouthT, bindWorldByTransform).GetColumn(3);
                Vector3 toMouth = mouthP - headP;
                toMouth = toMouth - Vector3.Dot(toMouth, upVec) * upVec;
                if (toMouth.sqrMagnitude > 1e-10f)
                {
                    if (Vector3.Dot(toMouth, fwdVec) < 0f)
                    {
                        fwdVec = -fwdVec;
                    }
                    fwdVerified = true;
                }
            }
            if (!fwdVerified && footLT != null && toeLT != null)
            {
                Vector3 footP = GetPeakBindMatrix(footLT, bindWorldByTransform).GetColumn(3);
                Vector3 toeP = GetPeakBindMatrix(toeLT, bindWorldByTransform).GetColumn(3);
                Vector3 toToe = toeP - footP;
                toToe = toToe - Vector3.Dot(toToe, upVec) * upVec;
                if (toToe.sqrMagnitude > 1e-10f)
                {
                    if (Vector3.Dot(toToe, fwdVec) < 0f)
                    {
                        fwdVec = -fwdVec;
                    }
                    fwdVerified = true;
                }
            }

            // Re-orthogonalize upVec cleanly
            Vector3 orthoRight = Vector3.Cross(upVec, fwdVec);
            if (orthoRight.sqrMagnitude > 1e-10f)
            {
                orthoRight.Normalize();
                upVec = Vector3.Cross(fwdVec, orthoRight).normalized;
            }

            Quaternion peakCanonFrame = Quaternion.LookRotation(fwdVec, upVec);
            Quaternion invPeakCanonFrame = Quaternion.Inverse(peakCanonFrame);

            // Compute real-world leg length (using SMR transform scale so 0.01x/100x FBX bindposes measure true meters!)
            _peakLegLength = 0.72f;
            if (footLT != null && footRT != null)
            {
                Vector3 fl = GetPeakBindMatrix(footLT, bindWorldByTransform).GetColumn(3);
                Vector3 fr = GetPeakBindMatrix(footRT, bindWorldByTransform).GetColumn(3);
                Vector3 avgFoot = (fl + fr) * 0.5f;
                Vector3 bindLegVec = hipBindPos - avgFoot;
                float proj;
                if (_peakMainRenderer != null)
                {
                    Vector3 worldLegVec = _peakMainRenderer.transform.TransformVector(bindLegVec);
                    Vector3 worldUpDir = _peakMainRenderer.transform.TransformDirection(upVec).normalized;
                    proj = Vector3.Dot(worldLegVec, worldUpDir);
                }
                else
                {
                    proj = Vector3.Dot(bindLegVec, upVec);
                }

                if (proj > 0.1f && proj < 2.5f)
                {
                    _peakLegLength = proj;
                }
            }

            // Unit down vector in hip's local space (scale-independent)
            _peakHipBindDownLocal = (Quaternion.Inverse(hipBindRot) * (-upVec)).normalized;

            AddBoneMapping("hips", BodypartType.Hip, BodypartType.Mid, "spine", true, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("spine", BodypartType.Mid, BodypartType.Torso, "chest", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("chest", BodypartType.Torso, BodypartType.Head, "head", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("neck", BodypartType.Neck, BodypartType.Head, "head", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("head", BodypartType.Head, BodypartType.Final, null, false, peakBones, bindWorldByTransform, invPeakCanonFrame);

            AddBoneMapping("leftShoulder", BodypartType.Shoulder_L, BodypartType.Arm_L, "leftUpperArm", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("leftUpperArm", BodypartType.Arm_L, BodypartType.Elbow_L, "leftLowerArm", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("leftLowerArm", BodypartType.Elbow_L, BodypartType.Hand_L, "leftHand", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("leftHand", BodypartType.Hand_L, BodypartType.Final, null, false, peakBones, bindWorldByTransform, invPeakCanonFrame);

            AddBoneMapping("rightShoulder", BodypartType.Shoulder_R, BodypartType.Arm_R, "rightUpperArm", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("rightUpperArm", BodypartType.Arm_R, BodypartType.Elbow_R, "rightLowerArm", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("rightLowerArm", BodypartType.Elbow_R, BodypartType.Hand_R, "rightHand", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("rightHand", BodypartType.Hand_R, BodypartType.Final, null, false, peakBones, bindWorldByTransform, invPeakCanonFrame);

            AddBoneMapping("leftUpperLeg", BodypartType.Leg_L, BodypartType.Knee_L, "leftLowerLeg", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("leftLowerLeg", BodypartType.Knee_L, BodypartType.Foot_L, "leftFoot", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("leftFoot", BodypartType.Foot_L, BodypartType.Final, null, false, peakBones, bindWorldByTransform, invPeakCanonFrame);

            AddBoneMapping("rightUpperLeg", BodypartType.Leg_R, BodypartType.Knee_R, "rightLowerLeg", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("rightLowerLeg", BodypartType.Knee_R, BodypartType.Foot_R, "rightFoot", false, peakBones, bindWorldByTransform, invPeakCanonFrame);
            AddBoneMapping("rightFoot", BodypartType.Foot_R, BodypartType.Final, null, false, peakBones, bindWorldByTransform, invPeakCanonFrame);

            _calibrated = _mappings.Count > 0;
            if (_calibrated)
            {
                Vector3 smrScale = _peakMainRenderer != null ? _peakMainRenderer.transform.lossyScale : Vector3.one;
                Plugin.Log.LogInfo(string.Format(
                    "[VrmAvatarController] Calibrated {0} bones on '{1}' (layer={2}, peakLegLen={3:F2}m, up={4}, fwd={5}, fwdVerified={6}, smrScale={7}, hipInBind={8})",
                    _mappings.Count,
                    gameObject.name,
                    _lastAppliedLayer,
                    _peakLegLength,
                    upVec.ToString("F2"),
                    fwdVec.ToString("F2"),
                    fwdVerified,
                    smrScale.ToString("F3"),
                    bindWorldByTransform.ContainsKey(hipT)));
            }
            return _calibrated;
        }

        private void AddBoneMapping(
            string vrmBoneName,
            BodypartType peakPart,
            BodypartType peakChildPart,
            string vrmChildBoneName,
            bool isHip,
            Dictionary<BodypartType, Transform> peakBones,
            Dictionary<Transform, Matrix4x4> bindWorldByTransform,
            Quaternion invPeakCanonFrame)
        {
            Transform vrmBone;
            if (!_vrm.HumanoidBones.TryGetValue(vrmBoneName, out vrmBone) || vrmBone == null) return;

            Transform peakBone;
            if (!peakBones.TryGetValue(peakPart, out peakBone) || peakBone == null) return;

            Matrix4x4 peakBind = GetPeakBindMatrix(peakBone, bindWorldByTransform);
            Quaternion peakBindRot = ExtractOrthonormalRotation(peakBind);
            Quaternion peakBindCanon = invPeakCanonFrame * peakBindRot;

            Quaternion vrmBindCanon;
            if (!_vrm.RestWorldRotations.TryGetValue(vrmBoneName, out vrmBindCanon))
            {
                vrmBindCanon = Quaternion.identity;
            }

            Quaternion limbAlign = Quaternion.identity;
            if (peakChildPart != BodypartType.Final && !string.IsNullOrEmpty(vrmChildBoneName))
            {
                Transform peakChild;
                Vector3 vrmPosA, vrmPosB;
                if (peakBones.TryGetValue(peakChildPart, out peakChild) && peakChild != null &&
                    _vrm.RestWorldPositions.TryGetValue(vrmBoneName, out vrmPosA) &&
                    _vrm.RestWorldPositions.TryGetValue(vrmChildBoneName, out vrmPosB))
                {
                    Vector3 pPosA = peakBind.GetColumn(3);
                    Vector3 pPosB = GetPeakBindMatrix(peakChild, bindWorldByTransform).GetColumn(3);
                    Vector3 peakDirCanon = invPeakCanonFrame * (pPosB - pPosA);
                    Vector3 vrmDirCanon = vrmPosB - vrmPosA;

                    if (peakDirCanon.sqrMagnitude > 1e-10f && vrmDirCanon.sqrMagnitude > 1e-10f)
                    {
                        float angle = Vector3.Angle(vrmDirCanon, peakDirCanon);
                        if (angle > 0.5f && angle < 70f)
                        {
                            limbAlign = Quaternion.FromToRotation(vrmDirCanon.normalized, peakDirCanon.normalized);
                        }
                    }
                }
            }

            BoneMapping bm = new BoneMapping();
            bm.VrmBoneName = vrmBoneName;
            bm.VrmBone = vrmBone;
            bm.PeakBone = peakBone;
            bm.RotationOffset = Quaternion.Inverse(peakBindCanon) * limbAlign * vrmBindCanon;
            bm.IsHip = isHip;
            _mappings.Add(bm);
        }

        private Matrix4x4 GetPeakBindMatrix(Transform peakBone, Dictionary<Transform, Matrix4x4> bindWorldByTransform)
        {
            Matrix4x4 m;
            if (bindWorldByTransform.TryGetValue(peakBone, out m))
            {
                return m;
            }
            foreach (KeyValuePair<Transform, Matrix4x4> kvp in bindWorldByTransform)
            {
                if (kvp.Key != null && string.Equals(kvp.Key.name, peakBone.name, StringComparison.OrdinalIgnoreCase))
                {
                    return kvp.Value;
                }
            }
            Matrix4x4 rootInv = transform.worldToLocalMatrix;
            return rootInv * peakBone.localToWorldMatrix;
        }

        private static Quaternion ExtractOrthonormalRotation(Matrix4x4 m)
        {
            Vector3 col0 = new Vector3(m.m00, m.m10, m.m20);
            Vector3 col1 = new Vector3(m.m01, m.m11, m.m21);
            Vector3 col2 = new Vector3(m.m02, m.m12, m.m22);

            if (col2.sqrMagnitude < 1e-12f || col1.sqrMagnitude < 1e-12f)
            {
                return Quaternion.identity;
            }

            Vector3 fwd = col2.normalized;
            Vector3 up = col1 - Vector3.Dot(col1, fwd) * fwd;
            if (up.sqrMagnitude < 1e-12f)
            {
                up = Vector3.Cross(fwd, col0);
            }
            if (up.sqrMagnitude < 1e-12f)
            {
                return Quaternion.identity;
            }
            up.Normalize();
            return Quaternion.LookRotation(fwd, up);
        }

        private void ResolveMissingBonesByName(Dictionary<BodypartType, Transform> peakBones, Dictionary<string, Transform> byName)
        {
            MapByNameAliases(peakBones, byName, BodypartType.Hip, new string[] { "Hip", "Hips", "Pelvis" });
            MapByNameAliases(peakBones, byName, BodypartType.Mid, new string[] { "Mid", "Spine", "Spine_01", "Spine1" });
            MapByNameAliases(peakBones, byName, BodypartType.Torso, new string[] { "Torso", "Chest", "Spine_02", "Spine2" });
            MapByNameAliases(peakBones, byName, BodypartType.Neck, new string[] { "Neck" });
            MapByNameAliases(peakBones, byName, BodypartType.Head, new string[] { "Head" });
            MapByNameAliases(peakBones, byName, BodypartType.Mouth, new string[] { "Mouth", "Jaw", "Jaw_U", "Jaw_D" });
            MapByNameAliases(peakBones, byName, BodypartType.Shoulder_L, new string[] { "Shoulder_L", "Clavicle_L", "LeftShoulder" });
            MapByNameAliases(peakBones, byName, BodypartType.Arm_L, new string[] { "Arm_L", "UpperArm_L", "LeftArm" });
            MapByNameAliases(peakBones, byName, BodypartType.Elbow_L, new string[] { "Elbow_L", "Forearm_L", "LowerArm_L", "LeftForeArm" });
            MapByNameAliases(peakBones, byName, BodypartType.Hand_L, new string[] { "Hand_L", "LeftHand" });
            MapByNameAliases(peakBones, byName, BodypartType.Shoulder_R, new string[] { "Shoulder_R", "Clavicle_R", "RightShoulder" });
            MapByNameAliases(peakBones, byName, BodypartType.Arm_R, new string[] { "Arm_R", "UpperArm_R", "RightArm" });
            MapByNameAliases(peakBones, byName, BodypartType.Elbow_R, new string[] { "Elbow_R", "Forearm_R", "LowerArm_R", "RightForeArm" });
            MapByNameAliases(peakBones, byName, BodypartType.Hand_R, new string[] { "Hand_R", "RightHand" });
            MapByNameAliases(peakBones, byName, BodypartType.Leg_L, new string[] { "Leg_L", "Thigh_L", "UpperLeg_L", "LeftUpLeg" });
            MapByNameAliases(peakBones, byName, BodypartType.Knee_L, new string[] { "Knee_L", "Calf_L", "LowerLeg_L", "LeftLeg" });
            MapByNameAliases(peakBones, byName, BodypartType.Foot_L, new string[] { "Foot_L", "LeftFoot" });
            MapByNameAliases(peakBones, byName, BodypartType.Toe_L, new string[] { "Toe_L", "Toes_L", "LeftToeBase", "LeftToes" });
            MapByNameAliases(peakBones, byName, BodypartType.Leg_R, new string[] { "Leg_R", "Thigh_R", "UpperLeg_R", "RightUpLeg" });
            MapByNameAliases(peakBones, byName, BodypartType.Knee_R, new string[] { "Knee_R", "Calf_R", "LowerLeg_R", "RightLeg" });
            MapByNameAliases(peakBones, byName, BodypartType.Foot_R, new string[] { "Foot_R", "RightFoot" });
        }

        private static void MapByNameAliases(
            Dictionary<BodypartType, Transform> target,
            Dictionary<string, Transform> byName,
            BodypartType part,
            string[] aliases)
        {
            if (target.ContainsKey(part) && target[part] != null) return;

            for (int i = 0; i < aliases.Length; i++)
            {
                Transform t;
                if (byName.TryGetValue(aliases[i], out t) && t != null)
                {
                    target[part] = t;
                    return;
                }
            }
            foreach (KeyValuePair<string, Transform> kvp in byName)
            {
                for (int i = 0; i < aliases.Length; i++)
                {
                    if (kvp.Key.IndexOf(aliases[i], StringComparison.OrdinalIgnoreCase) >= 0)
                    {
                        target[part] = kvp.Value;
                        return;
                    }
                }
            }
        }

        private void LateUpdate()
        {
            if (!_active || _vrm == null || _vrm.RootObject == null) return;

            if (_character != null && _character.IsGhost)
            {
                if (_vrm.RootObject.activeSelf) _vrm.RootObject.SetActive(false);
                return;
            }
            if (!_vrm.RootObject.activeSelf)
            {
                _vrm.RootObject.SetActive(true);
            }

            SyncLayerFromTarget();

            if (!_calibrated && !TryCalibrateBones())
            {
                return;
            }

            float scale = Plugin.CfgModelScale.Value;
            ApplyScale(scale);

            for (int i = 0; i < _mappings.Count; i++)
            {
                BoneMapping bm = _mappings[i];
                if (bm.PeakBone == null || bm.VrmBone == null) continue;

                if (bm.IsHip)
                {
                    Vector3 targetHipPos = bm.PeakBone.position;

                    if (Plugin.CfgAnchorFeetToGround.Value)
                    {
                        float vrmLegLen = _vrm.Asset.RestHipHeight * scale;
                        float legDelta = _peakLegLength - vrmLegLen;
                        float uprightFactor = 1f;
                        if (_character != null && _character.data != null)
                        {
                            uprightFactor = Mathf.Clamp01(_character.data.currentRagdollControll);
                        }
                        Vector3 hipDownWorld = bm.PeakBone.rotation * _peakHipBindDownLocal;
                        targetHipPos += hipDownWorld * (legDelta * uprightFactor);
                    }

                    targetHipPos.y += Plugin.CfgHeightOffset.Value;

                    Vector3 currentHipOffset = bm.VrmBone.position - _vrm.RootObject.transform.position;
                    _vrm.RootObject.transform.position = targetHipPos - currentHipOffset;
                }

                bm.VrmBone.rotation = bm.PeakBone.rotation * bm.RotationOffset;
            }

            UpdateFirstPersonFlags();
            SyncVisualSettingsLive();
            _springSolver.Step(Time.deltaTime, Plugin.CfgEnableSpringBones.Value);
            _exprController.Update(Time.deltaTime, _character, Plugin.CfgEnableExpressions.Value);
            UpdateCharacterAudio(Time.deltaTime);
        }

        private void SetupVoiceAudioSource()
        {
            _voiceAudioSource = null;
            _voiceEchoFilter = null;
            _voiceReverbFilter = null;
            if (_vrm == null || _vrm.RootObject == null || _character == null) return;

            Transform anchor = _vrm.RootObject.transform;
            Transform headBone;
            if (_vrm.HumanoidBones != null && _vrm.HumanoidBones.TryGetValue("head", out headBone) && headBone != null)
            {
                anchor = headBone;
            }

            _voiceAudioSource = anchor.gameObject.AddComponent<AudioSource>();
            _voiceAudioSource.playOnAwake = false;
            _voiceAudioSource.loop = false;
            _voiceAudioSource.rolloffMode = AudioRolloffMode.Logarithmic;
            _voiceAudioSource.minDistance = 2.5f;
            _voiceAudioSource.maxDistance = 60f;
            _voiceAudioSource.dopplerLevel = _character.IsLocal ? 0f : 0.7f;
            _voiceAudioSource.spatialBlend = _character.IsLocal ? 0.2f : 1.0f;
            _voiceAudioSource.volume = Plugin.CfgAudioVolume != null ? Plugin.CfgAudioVolume.Value : 0.75f;

            // Canyon echo + mountain reverb enabled exclusively during falling phoeba* screams (Wilhelm scream effect)
            _voiceEchoFilter = anchor.gameObject.AddComponent<AudioEchoFilter>();
            _voiceEchoFilter.delay = 210f;
            _voiceEchoFilter.decayRatio = 0.56f;
            _voiceEchoFilter.dryMix = 1.0f;
            _voiceEchoFilter.wetMix = 0.58f;
            _voiceEchoFilter.enabled = false;

            _voiceReverbFilter = anchor.gameObject.AddComponent<AudioReverbFilter>();
            _voiceReverbFilter.reverbPreset = AudioReverbPreset.Mountains;
            _voiceReverbFilter.enabled = false;
        }

        private void ResetAudioTracking()
        {
            _wasAirborne = false;
            _fallClipsPlayedThisFall = 0;
            _isFallScreamActive = false;
            _fallScreamElapsed = 0f;
            _fallScreamStartPitch = 1.0f;
            _lastIdleClipIndex = -1;
            _lastFallClipIndex = -1;
            _hasLastAudioHipY = false;
            _nextIdleAudioTime = Time.unscaledTime + UnityEngine.Random.Range(8f, 16f);
            SetFallScreamFilters(false);
        }

        private void SetFallScreamFilters(bool enabled)
        {
            if (_voiceEchoFilter != null) _voiceEchoFilter.enabled = enabled;
            if (_voiceReverbFilter != null) _voiceReverbFilter.enabled = enabled;
            if (!enabled && _voiceAudioSource != null)
            {
                _voiceAudioSource.pitch = 1.0f;
            }
        }

        private void StopCharacterAudio()
        {
            _isFallScreamActive = false;
            SetFallScreamFilters(false);
            if (_voiceAudioSource != null && _voiceAudioSource.isPlaying)
            {
                _voiceAudioSource.Stop();
            }
        }

        public void PlaySyncedVoiceClip(CharacterAudioCategory category, int clipIndex)
        {
            if (!_active || _vrm == null || _vrm.Asset == null || _character == null) return;
            if (Plugin.CfgEnableCharacterAudio != null && !Plugin.CfgEnableCharacterAudio.Value) return;
            if (category == CharacterAudioCategory.IdleMoving &&
                Plugin.CfgEnableIdleAudio != null && !Plugin.CfgEnableIdleAudio.Value)
            {
                return;
            }
            if (!VrmAudioManager.IsReady || !VrmAudioManager.SupportsAudioForModel(_vrm.Asset.SourcePath)) return;

            AudioClip clip = VrmAudioManager.GetClip(_vrm.Asset.SourcePath, category, clipIndex);
            if (clip == null) return;

            bool isFalling = (category == CharacterAudioCategory.Falling);
            float startPitch = (isFalling && _isFallScreamActive) ? 0.86f : 1.0f;
            PlayVoiceClipInternal(clip, isFalling, isFalling, startPitch);
        }

        private void PlayVoiceClipInternal(AudioClip clip, bool interruptCurrent, bool wilhelmFallEffect, float startPitch)
        {
            if (clip == null) return;
            if (_voiceAudioSource == null) SetupVoiceAudioSource();
            if (_voiceAudioSource == null) return;

            if (_voiceAudioSource.isPlaying)
            {
                if (!interruptCurrent) return;
                _voiceAudioSource.Stop();
            }

            float vol = Plugin.CfgAudioVolume != null ? Mathf.Clamp(Plugin.CfgAudioVolume.Value, 0f, 1.5f) : 0.75f;
            _voiceAudioSource.volume = vol;
            _voiceAudioSource.spatialBlend = (_character != null && _character.IsLocal) ? 0.2f : 1.0f;
            _voiceAudioSource.pitch = startPitch;
            _voiceAudioSource.clip = clip;

            if (wilhelmFallEffect)
            {
                _isFallScreamActive = true;
                _fallScreamElapsed = 0f;
                _fallScreamStartPitch = startPitch;
                _fallScreamEndTime = Time.unscaledTime + (clip.length / Mathf.Max(0.5f, startPitch)) + 2.4f;
                SetFallScreamFilters(true);
            }
            else
            {
                _isFallScreamActive = false;
                SetFallScreamFilters(false);
            }

            _voiceAudioSource.Play();
        }

        private void UpdateFallScreamEffect(float dt)
        {
            if (!_isFallScreamActive || _voiceAudioSource == null) return;

            _fallScreamElapsed += dt;
            AudioClip clip = _voiceAudioSource.clip;

            if (_voiceAudioSource.isPlaying && clip != null)
            {
                if (Plugin.CfgAudioVolume != null)
                {
                    _voiceAudioSource.volume = Mathf.Clamp(Plugin.CfgAudioVolume.Value, 0f, 1.5f);
                }

                // Always let the full phoeba* clip finish playing (even after landing),
                // stretching the trailing vowel with a downward Wilhelm cliff-fall pitch bend
                float progress = clip.length > 0.05f ? (_voiceAudioSource.time / clip.length) : 1f;
                if (progress > 0.28f)
                {
                    float t = Mathf.Clamp01((progress - 0.28f) / 0.72f);
                    float targetPitch = Mathf.Lerp(_fallScreamStartPitch, Mathf.Max(0.68f, _fallScreamStartPitch - 0.28f), t);
                    _voiceAudioSource.pitch = Mathf.Lerp(_voiceAudioSource.pitch, targetPitch, Mathf.Clamp01(dt * 8f));
                }
                _fallScreamEndTime = Mathf.Max(_fallScreamEndTime, Time.unscaledTime + 1.8f);
            }
            else if (Time.unscaledTime >= _fallScreamEndTime)
            {
                _isFallScreamActive = false;
                SetFallScreamFilters(false);
            }
        }

        private void UpdateCharacterAudio(float dt)
        {
            if (_character == null || _character.data == null) return;
            if (_vrm == null || _vrm.Asset == null) return;

            bool audioEnabled = Plugin.CfgEnableCharacterAudio != null && Plugin.CfgEnableCharacterAudio.Value;
            if (!audioEnabled || !VrmAudioManager.IsReady || !VrmAudioManager.SupportsAudioForModel(_vrm.Asset.SourcePath))
            {
                StopCharacterAudio();
                return;
            }

            // Update Wilhelm fall pitch/echo envelope for BOTH local and remote players
            UpdateFallScreamEffect(dt);

            if (!_character.IsLocal) return;

            if (_voiceAudioSource != null && !_isFallScreamActive && Plugin.CfgAudioVolume != null)
            {
                _voiceAudioSource.volume = Mathf.Clamp(Plugin.CfgAudioVolume.Value, 0f, 1.5f);
            }

            CharacterData d = _character.data;
            if (d.dead || d.passedOut || d.fullyPassedOut)
            {
                _wasAirborne = false;
                _fallClipsPlayedThisFall = 0;
                return;
            }

            Transform hipRef = _vrm.RootObject != null ? _vrm.RootObject.transform : transform;
            Transform vrmHips;
            if (_vrm.HumanoidBones != null && _vrm.HumanoidBones.TryGetValue("hips", out vrmHips) && vrmHips != null)
            {
                hipRef = vrmHips;
            }

            float curY = hipRef.position.y;
            float measuredDownSpeed = 0f;
            if (_hasLastAudioHipY && dt > 0.0001f)
            {
                measuredDownSpeed = (_lastAudioHipY - curY) / dt;
            }
            _lastAudioHipY = curY;
            _hasLastAudioHipY = true;

            bool isClimbingOrCarried = d.isClimbingAnything || d.isClimbing || d.isRopeClimbing || d.isVineClimbing || d.carrier != null;

            // 1. Falling detection -> exclusively play phoeba* clips with Wilhelm pitch-stretch & mountain echo
            if (!d.isGrounded && !isClimbingOrCarried)
            {
                if (!_wasAirborne)
                {
                    _wasAirborne = true;
                    _fallClipsPlayedThisFall = 0;
                    _airPeakY = Mathf.Max(curY, d.lastGroundedHeight);
                }
                else if (curY > _airPeakY)
                {
                    _airPeakY = curY;
                }

                float dropHeight = _airPeakY - curY;
                float minDrop = Plugin.CfgFallAudioMinHeight != null ? Plugin.CfgFallAudioMinHeight.Value : 4.0f;
                float downSpeed = Mathf.Max(-d.avarageVelocity.y, measuredDownSpeed);

                bool shouldStartFirstScream = (_fallClipsPlayedThisFall == 0) &&
                    dropHeight >= minDrop &&
                    downSpeed >= 4.5f &&
                    Time.unscaledTime >= _nextFallAudioTime;

                // If still plummeting down a tall cliff after the first phoeba* clip ends, chain one extended continuation
                bool shouldChainContinuation = (_fallClipsPlayedThisFall == 1) &&
                    (_voiceAudioSource == null || !_voiceAudioSource.isPlaying) &&
                    dropHeight >= (minDrop + 5.0f) &&
                    downSpeed >= 5.5f;

                if (shouldStartFirstScream || shouldChainContinuation)
                {
                    int clipIdx = VrmAudioManager.PickRandomClipIndex(_vrm.Asset.SourcePath, CharacterAudioCategory.Falling, _lastFallClipIndex);
                    if (clipIdx >= 0)
                    {
                        AudioClip clip = VrmAudioManager.GetClip(_vrm.Asset.SourcePath, CharacterAudioCategory.Falling, clipIdx);
                        if (clip != null)
                        {
                            float startPitch = shouldChainContinuation ? 0.86f : 1.0f;
                            _lastFallClipIndex = clipIdx;
                            _fallClipsPlayedThisFall++;
                            _nextFallAudioTime = Time.unscaledTime + 2.5f;
                            // Delay next idle chatter after a fall scream
                            _nextIdleAudioTime = Time.unscaledTime + UnityEngine.Random.Range(10f, 20f);
                            PlayVoiceClipInternal(clip, true, true, startPitch);
                            if (Plugin.Instance != null)
                            {
                                Plugin.Instance.BroadcastCharacterAudio(CharacterAudioCategory.Falling, clipIdx);
                            }
                        }
                    }
                }
                return;
            }

            // Landed or climbing: reset fall state
            _wasAirborne = false;
            _fallClipsPlayedThisFall = 0;

            // 2. Idle / moving ambient voice -> exclusively play phoebe* clips
            if (isClimbingOrCarried) return;
            if (Plugin.CfgEnableIdleAudio != null && !Plugin.CfgEnableIdleAudio.Value) return;
            if (_isFallScreamActive) return;
            if (_voiceAudioSource != null && _voiceAudioSource.isPlaying) return;
            if (Time.unscaledTime < _nextIdleAudioTime) return;

            // Avoid talking over the player's own microphone voice chat
            if (_character.refs != null && _character.refs.animatedMouth != null && _character.refs.animatedMouth.isSpeaking)
            {
                _nextIdleAudioTime = Time.unscaledTime + 3.0f;
                return;
            }

            int idleIdx = VrmAudioManager.PickRandomClipIndex(_vrm.Asset.SourcePath, CharacterAudioCategory.IdleMoving, _lastIdleClipIndex);
            if (idleIdx >= 0)
            {
                AudioClip clip = VrmAudioManager.GetClip(_vrm.Asset.SourcePath, CharacterAudioCategory.IdleMoving, idleIdx);
                if (clip != null)
                {
                    _lastIdleClipIndex = idleIdx;
                    float baseInterval = Plugin.CfgIdleAudioInterval != null ? Plugin.CfgIdleAudioInterval.Value : 20f;
                    float minWait = Mathf.Max(4f, baseInterval * 0.65f);
                    float maxWait = Mathf.Max(minWait + 2f, baseInterval * 1.35f);
                    _nextIdleAudioTime = Time.unscaledTime + UnityEngine.Random.Range(minWait, maxWait);
                    PlayVoiceClipInternal(clip, false, false, 1.0f);
                    if (Plugin.Instance != null)
                    {
                        Plugin.Instance.BroadcastCharacterAudio(CharacterAudioCategory.IdleMoving, idleIdx);
                    }
                }
            }
        }

        private void SyncVisualSettingsLive()
        {
            if (_vrm == null || _vrm.Asset == null) return;

            bool wantToonFlat = Plugin.CfgToonFlatShading == null || Plugin.CfgToonFlatShading.Value;
            if (!_toonModeInitialized || wantToonFlat != _lastAppliedToonFlat)
            {
                _toonModeInitialized = true;
                _lastAppliedToonFlat = wantToonFlat;
                if (_vrm.InstanceMaterials != null)
                {
                    for (int i = 0; i < _vrm.InstanceMaterials.Length && i < _vrm.Asset.Materials.Length; i++)
                    {
                        VrmLoader.ApplyShaderMode(_vrm.InstanceMaterials[i], _vrm.Asset.Materials[i], wantToonFlat);
                    }
                }
            }

            float wantOutlineScale = Plugin.CfgOutlineScale != null ? Plugin.CfgOutlineScale.Value : 0.85f;
            if (Mathf.Abs(wantOutlineScale - _lastAppliedOutlineScale) > 0.005f)
            {
                _lastAppliedOutlineScale = wantOutlineScale;
                VrmLoader.UpdateOutlineThickness(_vrm, wantOutlineScale);
            }
        }

        private void UpdateFirstPersonFlags()
        {
            bool isFirstPerson = false;
            if (_character != null)
            {
                bool spectatingOrGod = false;
                MainCameraMovement mcm = MainCameraMovement.Instance;
                if (mcm != null)
                {
                    spectatingOrGod = MainCameraMovement.IsSpectating || IsGodCamActive(mcm);
                }

                bool aliveAndAwake = _character.data == null || (!_character.data.dead && !_character.data.fullyPassedOut);
                bool isLocalFp = _character.IsLocal && aliveAndAwake && !spectatingOrGod;
                bool isCarriedByLocal = _character.data != null && _character.data.carrier != null && _character.data.carrier.IsLocal;
                isFirstPerson = isLocalFp || isCarriedByLocal;
            }

            _shouldHideHeadForMainCam = isFirstPerson && Plugin.CfgHideHeadInFirstPerson.Value;
            _shouldHideTorsoForMainCam = isFirstPerson && Plugin.CfgHideTorsoInFirstPerson.Value;
            _shouldHideLimbsForMainCam = isFirstPerson && Plugin.CfgHideLimbsInFirstPerson.Value;

            bool anyHide = _shouldHideHeadForMainCam || _shouldHideTorsoForMainCam || _shouldHideLimbsForMainCam;
            if (anyHide)
            {
                // Per-camera switching is only needed while something must be hidden from the main camera.
                HookCameraRendering();
                _shadowStateApplied = false;
                return;
            }

            UnhookCameraRendering();

            // Everything visible to every camera: apply once, then only again if outlines are toggled.
            bool outlinesOn = Plugin.CfgEnableOutlines == null || Plugin.CfgEnableOutlines.Value;
            if (!_shadowStateApplied || outlinesOn != _lastAppliedOutlinesOn)
            {
                ApplyShadowModes(ShadowCastingMode.On, ShadowCastingMode.On, ShadowCastingMode.On, false, outlinesOn, outlinesOn, outlinesOn);
                _shadowStateApplied = true;
                _lastAppliedOutlinesOn = outlinesOn;
            }
        }

        private void OnDisable()
        {
            if (_vrm != null && _vrm.RootObject != null) _vrm.RootObject.SetActive(false);
        }

        private void OnEnable()
        {
            if (_active && _vrm != null && _vrm.RootObject != null) _vrm.RootObject.SetActive(true);
        }

        private void OnDestroy()
        {
            UnhookCameraRendering();
            RestoreVanillaRenderers();
            DestroyVrmInstance();
        }

        private void DestroyVrmInstance()
        {
            _voiceAudioSource = null;
            _voiceEchoFilter = null;
            _voiceReverbFilter = null;
            _isFallScreamActive = false;
            if (_vrm != null)
            {
                if (_vrm.InstanceMaterials != null)
                {
                    for (int i = 0; i < _vrm.InstanceMaterials.Length; i++)
                    {
                        if (_vrm.InstanceMaterials[i] != null) Destroy(_vrm.InstanceMaterials[i]);
                    }
                }
                if (_vrm.InstanceOutlineMaterials != null)
                {
                    for (int i = 0; i < _vrm.InstanceOutlineMaterials.Length; i++)
                    {
                        if (_vrm.InstanceOutlineMaterials[i] != null) Destroy(_vrm.InstanceOutlineMaterials[i]);
                    }
                }
                if (_vrm.InstanceCapMaterials != null)
                {
                    for (int i = 0; i < _vrm.InstanceCapMaterials.Count; i++)
                    {
                        if (_vrm.InstanceCapMaterials[i] != null) Destroy(_vrm.InstanceCapMaterials[i]);
                    }
                }
                if (_vrm.RootObject != null) Destroy(_vrm.RootObject);
                _vrm = null;
            }
        }
    }
}
