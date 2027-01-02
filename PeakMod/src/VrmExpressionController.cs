using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

namespace PhoebeChubbyPeakMod
{
    /// <summary>
    /// Drives VRM 1.0 facial expressions (auto-blink, PEAK voice chat lip-sync,
    /// gameplay status reactions, and manual expression presets including custom expressions like 菲八).
    /// </summary>
    public class VrmExpressionController
    {
        private static readonly FieldInfo EmotingField = typeof(CharacterAnimations).GetField(
            "emoting", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private static bool IsCharacterEmoting(CharacterAnimations anims)
        {
            if (anims == null || EmotingField == null) return false;
            try { return (bool)EmotingField.GetValue(anims); }
            catch { return false; }
        }

        private VrmInstance _vrm;
        private readonly Dictionary<string, ExpressionBlueprint> _exprByName = new Dictionary<string, ExpressionBlueprint>(StringComparer.OrdinalIgnoreCase);
        private readonly List<string> _selectableNames = new List<string>();

        private float _blinkTimer;
        private float _blinkDuration;
        private bool _isBlinking;
        private float _blinkElapsed;
        private float _smoothedVoice;

        private int _manualIndex; // 0 = Auto

        public string CurrentManualExpressionName
        {
            get
            {
                if (_manualIndex <= 0 || _manualIndex >= _selectableNames.Count) return "Auto";
                return _selectableNames[_manualIndex];
            }
        }

        public List<string> SelectableNames
        {
            get { return _selectableNames; }
        }

        public void Initialize(VrmInstance vrm)
        {
            _vrm = vrm;
            _exprByName.Clear();
            _selectableNames.Clear();
            _selectableNames.Add("Auto");
            _manualIndex = 0;

            if (vrm != null && vrm.Asset != null && vrm.Asset.Expressions != null)
            {
                for (int i = 0; i < vrm.Asset.Expressions.Count; i++)
                {
                    ExpressionBlueprint eb = vrm.Asset.Expressions[i];
                    _exprByName[eb.Name] = eb;
                    bool hasEffect = (eb.MorphBinds != null && eb.MorphBinds.Count > 0)
                        || (eb.MaterialColorBinds != null && eb.MaterialColorBinds.Count > 0);
                    if (eb.IsCustom && hasEffect)
                    {
                        _selectableNames.Add(eb.Name);
                    }
                }

                string[] emotionPresets = new string[] { "happy", "angry", "sad", "relaxed", "surprised" };
                for (int i = 0; i < emotionPresets.Length; i++)
                {
                    ExpressionBlueprint eb;
                    if (_exprByName.TryGetValue(emotionPresets[i], out eb))
                    {
                        bool hasEffect = (eb.MorphBinds != null && eb.MorphBinds.Count > 0)
                            || (eb.MaterialColorBinds != null && eb.MaterialColorBinds.Count > 0);
                        if (hasEffect)
                        {
                            _selectableNames.Add(emotionPresets[i]);
                        }
                    }
                }
            }

            _blinkTimer = UnityEngine.Random.Range(2.2f, 4.8f);
            _blinkDuration = 0.14f;
            _isBlinking = false;
            _blinkElapsed = 0f;
            _smoothedVoice = 0f;
        }

        public string CycleManualExpression()
        {
            if (_selectableNames.Count <= 1) return "Auto";
            _manualIndex = (_manualIndex + 1) % _selectableNames.Count;
            return CurrentManualExpressionName;
        }

        public void SetManualExpression(string name)
        {
            if (string.IsNullOrEmpty(name) || string.Equals(name, "Auto", StringComparison.OrdinalIgnoreCase))
            {
                _manualIndex = 0;
                return;
            }
            for (int i = 0; i < _selectableNames.Count; i++)
            {
                if (string.Equals(_selectableNames[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    _manualIndex = i;
                    return;
                }
            }
            _manualIndex = 0;
        }

        public void Update(float deltaTime, Character character, bool enabled)
        {
            if (_vrm == null || _vrm.Asset == null) return;

            ResetAllMorphsAndMaterials();
            if (!enabled) return;

            if (_manualIndex > 0 && _manualIndex < _selectableNames.Count)
            {
                ApplyExpression(_selectableNames[_manualIndex], 1f);
                return;
            }

            bool isDeadOrPassedOut = false;
            bool isRagdolling = false;
            bool isEmoting = false;
            float voiceAmp = 0f;

            if (character != null)
            {
                if (character.data != null)
                {
                    isDeadOrPassedOut = character.data.dead || character.data.fullyPassedOut || character.data.passedOut;
                    isRagdolling = !isDeadOrPassedOut && character.data.currentRagdollControll < 0.35f;
                }
                if (character.refs != null)
                {
                    if (character.refs.animations != null)
                        isEmoting = IsCharacterEmoting(character.refs.animations);
                    if (character.refs.animatedMouth != null && !isDeadOrPassedOut)
                        voiceAmp = Mathf.Clamp01(character.refs.animatedMouth.NormalizedAmplitude);
                }
            }

            if (isDeadOrPassedOut)
            {
                ApplyExpression("blink", 1f);
                ApplyExpression("sad", 1f);
                return;
            }

            if (isRagdolling)
            {
                ApplyExpression("surprised", 1f);
                return;
            }

            if (isEmoting)
            {
                ApplyExpression("happy", 1f);
                return;
            }

            UpdateBlink(deltaTime);

            _smoothedVoice = Mathf.Lerp(_smoothedVoice, voiceAmp, Mathf.Clamp01(deltaTime * 18f));
            if (_smoothedVoice > 0.08f)
            {
                float mouthWeight = Mathf.Clamp01((_smoothedVoice - 0.08f) * 1.4f);
                ApplyExpression("aa", mouthWeight);
            }
        }

        private void UpdateBlink(float dt)
        {
            if (!_isBlinking)
            {
                _blinkTimer -= dt;
                if (_blinkTimer <= 0f)
                {
                    _isBlinking = true;
                    _blinkElapsed = 0f;
                    _blinkDuration = UnityEngine.Random.Range(0.11f, 0.17f);
                }
                return;
            }

            _blinkElapsed += dt;
            if (_blinkElapsed >= _blinkDuration)
            {
                _isBlinking = false;
                _blinkTimer = UnityEngine.Random.Range(2.4f, 5.4f);
                return;
            }

            float t = _blinkElapsed / _blinkDuration;
            float weight = t < 0.5f ? (t * 2f) : ((1f - t) * 2f);
            ApplyExpression("blink", weight > 0.35f ? 1f : 0f);
        }

        private void ResetAllMorphsAndMaterials()
        {
            for (int i = 0; i < _vrm.AllRenderers.Count; i++)
            {
                SkinnedMeshRenderer smr = _vrm.AllRenderers[i];
                if (smr == null || smr.sharedMesh == null) continue;
                int count = smr.sharedMesh.blendShapeCount;
                for (int b = 0; b < count; b++)
                {
                    if (smr.GetBlendShapeWeight(b) != 0f)
                        smr.SetBlendShapeWeight(b, 0f);
                }
            }

            float brightness = (Plugin.CfgModelBrightness != null) ? Mathf.Clamp(Plugin.CfgModelBrightness.Value, 0.1f, 2.0f) : 0.50f;
            for (int i = 0; i < _vrm.InstanceMaterials.Length; i++)
            {
                Material mat = _vrm.InstanceMaterials[i];
                if (mat != null)
                {
                    Color baseCol = _vrm.Asset.Materials[i].BaseColor;
                    Color scaled = new Color(baseCol.r * brightness, baseCol.g * brightness, baseCol.b * brightness, baseCol.a);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", scaled);
                    if (mat.HasProperty("_Color")) mat.SetColor("_Color", scaled);
                }

                if (_vrm.InstanceOutlineMaterials != null && i < _vrm.InstanceOutlineMaterials.Length && _vrm.InstanceOutlineMaterials[i] != null)
                {
                    Material oMat = _vrm.InstanceOutlineMaterials[i];
                    Color oCol = _vrm.Asset.Materials[i].OutlineColor;
                    if (oMat.HasProperty("_BaseColor")) oMat.SetColor("_BaseColor", oCol);
                    if (oMat.HasProperty("_Color")) oMat.SetColor("_Color", oCol);
                }
            }

            if (_vrm.InstanceCapMaterials != null && _vrm.CapBaseColors != null)
            {
                for (int i = 0; i < _vrm.InstanceCapMaterials.Count && i < _vrm.CapBaseColors.Count; i++)
                {
                    Material cMat = _vrm.InstanceCapMaterials[i];
                    if (cMat == null) continue;
                    Color bc = _vrm.CapBaseColors[i];
                    Color sc = new Color(bc.r * brightness, bc.g * brightness, bc.b * brightness, 1f);
                    if (cMat.HasProperty("_BaseColor")) cMat.SetColor("_BaseColor", sc);
                    if (cMat.HasProperty("_Color")) cMat.SetColor("_Color", sc);
                }
            }
        }

        private void ApplyExpression(string name, float weight)
        {
            ExpressionBlueprint eb;
            if (!_exprByName.TryGetValue(name, out eb)) return;

            float effectiveWeight = eb.IsBinary ? (weight >= 0.5f ? 1f : 0f) : Mathf.Clamp01(weight);
            if (effectiveWeight <= 0.001f) return;

            for (int i = 0; i < eb.MorphBinds.Count; i++)
            {
                ExpressionMorphBind mb = eb.MorphBinds[i];
                List<SkinnedMeshRenderer> smrs;
                if (_vrm.NodeToRenderers != null && _vrm.NodeToRenderers.TryGetValue(mb.NodeIndex, out smrs) && smrs != null)
                {
                    for (int r = 0; r < smrs.Count; r++)
                    {
                        SkinnedMeshRenderer smr = smrs[r];
                        if (smr != null && smr.sharedMesh != null && mb.MorphIndex >= 0 && mb.MorphIndex < smr.sharedMesh.blendShapeCount)
                        {
                            smr.SetBlendShapeWeight(mb.MorphIndex, effectiveWeight * mb.Weight * 100f);
                        }
                    }
                }
            }

            for (int i = 0; i < eb.MaterialColorBinds.Count; i++)
            {
                ExpressionMaterialColorBind cb = eb.MaterialColorBinds[i];
                if (cb.MaterialIndex < 0 || cb.MaterialIndex >= _vrm.InstanceMaterials.Length) continue;
                if (!string.Equals(cb.BindType, "color", StringComparison.OrdinalIgnoreCase)) continue;

                Material mat = _vrm.InstanceMaterials[cb.MaterialIndex];
                if (mat == null) continue;
                float brightness = (Plugin.CfgModelBrightness != null) ? Mathf.Clamp(Plugin.CfgModelBrightness.Value, 0.1f, 2.0f) : 0.50f;
                Color baseCol = _vrm.Asset.Materials[cb.MaterialIndex].BaseColor;
                Color targetCol = cb.TargetValue;
                if (!_vrm.Asset.Materials[cb.MaterialIndex].IsTransparent)
                {
                    targetCol.a = baseCol.a;
                }
                Color blended = Color.Lerp(baseCol, targetCol, effectiveWeight);
                Color scaled = new Color(blended.r * brightness, blended.g * brightness, blended.b * brightness, blended.a);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", scaled);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", scaled);

                // Also hide/fade transparent outline material (e.g. hair FB when 菲八 sets alpha = 0)
                if (_vrm.Asset.Materials[cb.MaterialIndex].IsTransparent &&
                    _vrm.InstanceOutlineMaterials != null &&
                    cb.MaterialIndex < _vrm.InstanceOutlineMaterials.Length &&
                    _vrm.InstanceOutlineMaterials[cb.MaterialIndex] != null)
                {
                    Material oMat = _vrm.InstanceOutlineMaterials[cb.MaterialIndex];
                    Color oCol = _vrm.Asset.Materials[cb.MaterialIndex].OutlineColor;
                    oCol.a = blended.a;
                    if (oMat.HasProperty("_BaseColor")) oMat.SetColor("_BaseColor", oCol);
                    if (oMat.HasProperty("_Color")) oMat.SetColor("_Color", oCol);
                }
            }
        }
    }
}
