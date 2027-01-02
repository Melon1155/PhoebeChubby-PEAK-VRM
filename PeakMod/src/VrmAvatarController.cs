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

        private static readonly FieldInfo EmotingField = typeof(CharacterAnimations).GetField(
            "emoting", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static bool IsGodCamActive(MainCameraMovement mcm)
        {
            if (mcm == null || GodCamField == null) return false;
            try { return (bool)GodCamField.GetValue(mcm); }
            catch { return false; }
        }

        private static bool IsCharacterEmoting(CharacterAnimations anims)
        {
            if (anims == null || EmotingField == null) return false;
            try { return (bool)EmotingField.GetValue(anims); }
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

        // Hands-on-hips offsets were tuned on Phoebe; other models scale them by their hip width.
        // 0.0622 m = half the rest distance between Phoebe's upper-leg bones (measured from 菲比啾比.vrm).
        private const float ReferenceHalfHipWidth = 0.0622f;
        private float _hipWidthRatio = 1f;
        private readonly List<Renderer> _hatRendererBuffer = new List<Renderer>();

        // Idle hands-on-hips state
        private Vector3 _lastHipWorldPos;
        private bool _hasLastHipPos;
        private float _stationaryTimer;
        private float _handsOnHipsWeight;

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
                _hipWidthRatio = ComputeHipWidthRatio(_vrm);
                ApplyScale(Plugin.CfgModelScale.Value);
                SyncLayerFromTarget();
                _springSolver.Initialize(_vrm);
                _exprController.Initialize(_vrm);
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

            ApplyIdleHandsOnHips(scale, Time.deltaTime);

            UpdateFirstPersonFlags();
            SyncVisualSettingsLive();
            _springSolver.Step(Time.deltaTime, Plugin.CfgEnableSpringBones.Value);
            _exprController.Update(Time.deltaTime, _character, Plugin.CfgEnableExpressions.Value);
        }

        private bool ShouldDoHandsOnHips(float dt)
        {
            if (Plugin.CfgHandsOnHipsWhenIdle != null && !Plugin.CfgHandsOnHipsWhenIdle.Value)
            {
                return false;
            }

            // Passport dummy is always standing stationary — looks adorable with hands on hips!
            if (_dummy != null)
            {
                return true;
            }

            if (_character == null || _character.data == null)
            {
                return false;
            }

            CharacterData d = _character.data;
            if (d.dead || d.passedOut || d.fullyPassedOut) return false;
            if (!d.isGrounded) return false;
            if (d.currentRagdollControll < 0.7f) return false;
            if (d.isClimbingAnything || d.isClimbing || d.isRopeClimbing || d.isVineClimbing) return false;
            if (d.isReaching || d.IsCarryingCharacter || d.carrier != null) return false;
            if (d.isCrouching) return false;
            if (d.currentItem != null) return false;

            if (_character.refs != null && _character.refs.animations != null && IsCharacterEmoting(_character.refs.animations))
            {
                return false;
            }

            // Check local input & physics velocity
            if (d.worldMovementInput.sqrMagnitude > 0.02f) return false;
            Vector3 horizVel = new Vector3(d.avarageVelocity.x, 0f, d.avarageVelocity.z);
            if (horizVel.sqrMagnitude > 0.09f) return false;

            // Also measure actual hip world displacement (works reliably for remote multiplayer characters too!)
            Transform vrmHips;
            if (_vrm.HumanoidBones.TryGetValue("hips", out vrmHips) && vrmHips != null)
            {
                Vector3 curPos = vrmHips.position;
                if (_hasLastHipPos && dt > 0.0001f)
                {
                    Vector3 delta = curPos - _lastHipWorldPos;
                    delta.y = 0f;
                    float speed = delta.magnitude / dt;
                    _lastHipWorldPos = curPos;
                    if (speed > 0.25f) return false;
                }
                else
                {
                    _lastHipWorldPos = curPos;
                    _hasLastHipPos = true;
                }
            }

            return true;
        }

        private void ApplyIdleHandsOnHips(float scale, float dt)
        {
            if (_vrm == null || _vrm.HumanoidBones == null) return;

            bool stationary = ShouldDoHandsOnHips(dt);
            if (stationary)
            {
                _stationaryTimer += dt;
            }
            else
            {
                _stationaryTimer = 0f;
            }

            float targetWeight = (_dummy != null && stationary)
                ? 1f
                : ((stationary && _stationaryTimer >= 0.25f) ? 1f : 0f);

            float blendSpeed = targetWeight > _handsOnHipsWeight ? 5.5f : 10.0f;
            _handsOnHipsWeight = Mathf.MoveTowards(_handsOnHipsWeight, targetWeight, dt * blendSpeed);

            if (_handsOnHipsWeight <= 0.001f) return;

            // Smoothstep curve for natural ease-in/ease-out
            float w = _handsOnHipsWeight * _handsOnHipsWeight * (3f - 2f * _handsOnHipsWeight);

            Transform vrmHips;
            Quaternion hipsRestRot;
            if (!_vrm.HumanoidBones.TryGetValue("hips", out vrmHips) || vrmHips == null) return;
            if (!_vrm.RestWorldRotations.TryGetValue("hips", out hipsRestRot)) hipsRestRot = Quaternion.identity;

            // Character-aligned basis from current chest/hips orientation so arms follow torso cleanly
            Transform basisBone = vrmHips;
            Quaternion basisRestRot = hipsRestRot;
            Transform vrmChest;
            Quaternion chestRestRot;
            if (_vrm.HumanoidBones.TryGetValue("chest", out vrmChest) && vrmChest != null &&
                _vrm.RestWorldRotations.TryGetValue("chest", out chestRestRot))
            {
                basisBone = vrmChest;
                basisRestRot = chestRestRot;
            }

            Quaternion charRot = basisBone.rotation * Quaternion.Inverse(basisRestRot);
            Vector3 charRight = charRot * Vector3.right;
            Vector3 charUp = charRot * Vector3.up;
            Vector3 charFwd = charRot * Vector3.forward;

            SolveArmHandsOnHip(
                "leftShoulder", "leftUpperArm", "leftLowerArm", "leftHand",
                -1f, scale, w, vrmHips.position, charRot, charRight, charUp, charFwd);

            SolveArmHandsOnHip(
                "rightShoulder", "rightUpperArm", "rightLowerArm", "rightHand",
                +1f, scale, w, vrmHips.position, charRot, charRight, charUp, charFwd);
        }

        private void SolveArmHandsOnHip(
            string shoulderName,
            string upperName,
            string lowerName,
            string handName,
            float side,
            float scale,
            float weight,
            Vector3 hipsPos,
            Quaternion charRot,
            Vector3 charRight,
            Vector3 charUp,
            Vector3 charFwd)
        {
            Transform upperT, lowerT, handT;
            if (!_vrm.HumanoidBones.TryGetValue(upperName, out upperT) || upperT == null) return;
            if (!_vrm.HumanoidBones.TryGetValue(lowerName, out lowerT) || lowerT == null) return;
            if (!_vrm.HumanoidBones.TryGetValue(handName, out handT) || handT == null) return;

            Quaternion upperRestRot, lowerRestRot, handRestRot;
            Vector3 upperRestPos, lowerRestPos, handRestPos;
            if (!_vrm.RestWorldRotations.TryGetValue(upperName, out upperRestRot)) return;
            if (!_vrm.RestWorldRotations.TryGetValue(lowerName, out lowerRestRot)) return;
            if (!_vrm.RestWorldRotations.TryGetValue(handName, out handRestRot)) return;
            if (!_vrm.RestWorldPositions.TryGetValue(upperName, out upperRestPos)) return;
            if (!_vrm.RestWorldPositions.TryGetValue(lowerName, out lowerRestPos)) return;
            if (!_vrm.RestWorldPositions.TryGetValue(handName, out handRestPos)) return;

            // Relax shoulder cleanly toward neutral rest orientation so arms stay symmetrical
            Transform shoulderT;
            Quaternion shoulderRestRot;
            if (_vrm.HumanoidBones.TryGetValue(shoulderName, out shoulderT) && shoulderT != null &&
                _vrm.RestWorldRotations.TryGetValue(shoulderName, out shoulderRestRot))
            {
                Quaternion targetShoulderWorld = charRot * shoulderRestRot;
                shoulderT.rotation = Quaternion.Slerp(shoulderT.rotation, targetShoulderWorld, weight);
            }

            Quaternion animUpperRot = upperT.rotation;
            Quaternion animLowerRot = lowerT.rotation;
            Quaternion animHandRot = handT.rotation;

            Vector3 shoulderPos = upperT.position;
            float upperLen = (lowerT.position - shoulderPos).magnitude;
            float lowerLen = (handT.position - lowerT.position).magnitude;
            if (upperLen < 1e-4f || lowerLen < 1e-4f) return;

            // Place WRIST cleanly OUTSIDE Phoebe's waist/dress contour (dress max|X|=0.144 at Y=0.22,
            // mitten extends 0.057m past wrist with radius 0.036m), slightly forward on the hip
            // so the mittens kiss the outside of her hips with zero clipping into the dress!
            // Sideways distance scales with this model's hip width (ratio is 1.0 for Phoebe).
            Vector3 targetWristPos = hipsPos
                + charRight * (side * 0.168f * _hipWidthRatio * scale)
                + charUp * (0.038f * scale)
                + charFwd * (0.038f * scale);

            Vector3 toTarget = targetWristPos - shoulderPos;
            float dist = toTarget.magnitude;
            float minDist = Mathf.Abs(upperLen - lowerLen) + 0.002f * scale;
            float maxDist = (upperLen + lowerLen) - 0.002f * scale;
            if (dist < 1e-5f) return;
            float clampedDist = Mathf.Clamp(dist, minDist, maxDist);

            Vector3 targetDir = toTarget / dist;

            // Pole vector flares elbows cleanly outward to the sides and slightly back for a natural akimbo shape
            Vector3 poleHint = (charRight * (side * 1.0f) - charFwd * 0.28f + charUp * 0.12f).normalized;
            Vector3 bendDir = poleHint - Vector3.Dot(poleHint, targetDir) * targetDir;
            if (bendDir.sqrMagnitude < 1e-5f)
            {
                bendDir = charRight * side;
            }
            bendDir.Normalize();

            // Law of cosines for exact elbow position
            float cosAlpha = Mathf.Clamp(
                (upperLen * upperLen + clampedDist * clampedDist - lowerLen * lowerLen) / (2f * upperLen * clampedDist),
                -1f, 1f);
            float sinAlpha = Mathf.Sqrt(Mathf.Max(0f, 1f - cosAlpha * cosAlpha));

            Vector3 elbowPos = shoulderPos + (targetDir * cosAlpha + bendDir * sinAlpha) * upperLen;
            Vector3 desUpperDir = (elbowPos - shoulderPos).normalized;

            // Compute upper arm IK rotation from clean rest pose (prevents arm twist artifacts)
            Quaternion restUpperWorld = charRot * upperRestRot;
            Vector3 restUpperDir = (charRot * (lowerRestPos - upperRestPos)).normalized;
            Quaternion ikUpperRot = Quaternion.FromToRotation(restUpperDir, desUpperDir) * restUpperWorld;

            upperT.rotation = Quaternion.Slerp(animUpperRot, ikUpperRot, weight);

            // Compute lower arm IK rotation pointing from actual elbow to hip wrist target
            Vector3 restLowerDirInUpper = Quaternion.Inverse(upperRestRot) * (handRestPos - lowerRestPos).normalized;
            Quaternion straightLowerWorld = ikUpperRot * (Quaternion.Inverse(upperRestRot) * lowerRestRot);
            Vector3 straightLowerDir = (ikUpperRot * restLowerDirInUpper).normalized;
            Vector3 desLowerDir = (targetWristPos - lowerT.position).normalized;
            Quaternion ikLowerRot = Quaternion.FromToRotation(straightLowerDir, desLowerDir) * straightLowerWorld;

            lowerT.rotation = Quaternion.Slerp(animLowerRot, ikLowerRot, weight);

            // Aim mitten gently downward & slightly inward along the outer curve of the hip
            // (so the palm rests against the outside of the hip instead of poking into the torso)
            Quaternion alignedHandRot = ikLowerRot * (Quaternion.Inverse(lowerRestRot) * handRestRot);
            Vector3 curHandDir = desLowerDir;
            Vector3 desHandDir = (-charUp * 0.72f - charRight * (side * 0.45f) + charFwd * 0.52f).normalized;
            Quaternion ikHandRot = Quaternion.FromToRotation(curHandDir, desHandDir) * alignedHandRot;
            handT.rotation = Quaternion.Slerp(animHandRot, ikHandRot, weight);
        }

        private static float ComputeHipWidthRatio(VrmInstance vrm)
        {
            if (vrm == null || vrm.RestWorldPositions == null) return 1f;
            Vector3 l, r;
            if (!vrm.RestWorldPositions.TryGetValue("leftUpperLeg", out l) ||
                !vrm.RestWorldPositions.TryGetValue("rightUpperLeg", out r))
            {
                return 1f;
            }
            float halfWidth = Mathf.Abs(l.x - r.x) * 0.5f;
            if (halfWidth < 1e-4f) return 1f;
            return Mathf.Clamp(halfWidth / ReferenceHalfHipWidth, 0.6f, 1.6f);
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
