using System.Collections.Generic;
using UnityEngine;

namespace PhoebeChubbyPeakMod
{
    /// <summary>
    /// Lightweight VRM 1.0 Verlet spring-bone solver (hair, ribbons, accessories)
    /// with sphere/capsule collider support and teleport stabilization.
    /// </summary>
    public class VrmSpringBoneSolver
    {
        private class RuntimeCollider
        {
            public Transform Node;
            public bool IsCapsule;
            public Vector3 Offset;
            public Vector3 Tail;
            public float Radius;
        }

        private class RuntimeJoint
        {
            public Transform Transform;
            public Transform Parent;
            public Quaternion InitialLocalRotation;
            public Vector3 BoneAxis;
            public float BoneLength;
            public float HitRadius;
            public float Stiffness;
            public float DragForce;
            public float GravityPower;
            public Vector3 GravityDir;

            public Vector3 CurrentTail;
            public Vector3 PrevTail;
            public List<RuntimeCollider> Colliders;
        }

        private readonly List<RuntimeJoint> _joints = new List<RuntimeJoint>();
        private Transform _rootTransform;
        private Vector3 _lastRootPos;
        private bool _initialized;

        public void Initialize(VrmInstance vrm)
        {
            _joints.Clear();
            _initialized = false;
            if (vrm == null || vrm.Asset == null || vrm.Asset.SpringChains == null) return;

            _rootTransform = vrm.RootObject.transform;
            _lastRootPos = _rootTransform.position;

            List<RuntimeCollider> allColliders = new List<RuntimeCollider>();
            for (int i = 0; i < vrm.Asset.SpringColliders.Count; i++)
            {
                SpringColliderBlueprint cbp = vrm.Asset.SpringColliders[i];
                RuntimeCollider rc = new RuntimeCollider();
                rc.Node = (cbp.NodeIndex >= 0 && cbp.NodeIndex < vrm.NodeTransforms.Length)
                    ? vrm.NodeTransforms[cbp.NodeIndex]
                    : null;
                rc.IsCapsule = cbp.IsCapsule;
                rc.Offset = cbp.Offset;
                rc.Tail = cbp.Tail;
                rc.Radius = cbp.Radius;
                allColliders.Add(rc);
            }

            for (int c = 0; c < vrm.Asset.SpringChains.Count; c++)
            {
                SpringChainBlueprint chain = vrm.Asset.SpringChains[c];
                List<RuntimeCollider> chainColliders = new List<RuntimeCollider>();

                for (int g = 0; g < chain.ColliderGroups.Count; g++)
                {
                    int groupIdx = chain.ColliderGroups[g];
                    if (groupIdx >= 0 && groupIdx < vrm.Asset.SpringColliderGroups.Count)
                    {
                        int[] cIds = vrm.Asset.SpringColliderGroups[groupIdx];
                        for (int k = 0; k < cIds.Length; k++)
                        {
                            int cid = cIds[k];
                            if (cid >= 0 && cid < allColliders.Count && allColliders[cid].Node != null)
                            {
                                chainColliders.Add(allColliders[cid]);
                            }
                        }
                    }
                }

                for (int j = 0; j < chain.Joints.Count; j++)
                {
                    SpringJointBlueprint jbp = chain.Joints[j];
                    if (jbp.NodeIndex < 0 || jbp.NodeIndex >= vrm.NodeTransforms.Length) continue;

                    Transform boneT = vrm.NodeTransforms[jbp.NodeIndex];
                    Transform childT = null;
                    if (j + 1 < chain.Joints.Count)
                    {
                        int nextIdx = chain.Joints[j + 1].NodeIndex;
                        if (nextIdx >= 0 && nextIdx < vrm.NodeTransforms.Length)
                            childT = vrm.NodeTransforms[nextIdx];
                    }
                    else if (boneT.childCount > 0)
                    {
                        childT = boneT.GetChild(0);
                    }

                    if (childT == null) continue;

                    Vector3 localChildPos = boneT.InverseTransformPoint(childT.position);
                    float localLen = localChildPos.magnitude;
                    if (localLen < 0.0005f) continue;

                    RuntimeJoint rj = new RuntimeJoint();
                    rj.Transform = boneT;
                    rj.Parent = boneT.parent;
                    rj.InitialLocalRotation = boneT.localRotation;
                    rj.BoneAxis = localChildPos.normalized;
                    rj.BoneLength = localLen;
                    rj.HitRadius = jbp.HitRadius;
                    rj.Stiffness = Mathf.Clamp(jbp.Stiffness, 0.05f, 4.0f);
                    rj.DragForce = Mathf.Clamp(jbp.DragForce, 0.05f, 0.98f);
                    rj.GravityPower = jbp.GravityPower;
                    rj.GravityDir = jbp.GravityDir.normalized;
                    rj.Colliders = chainColliders;

                    rj.CurrentTail = childT.position;
                    rj.PrevTail = childT.position;
                    _joints.Add(rj);
                }
            }

            _initialized = true;
        }

        public void ResetToRest()
        {
            for (int i = 0; i < _joints.Count; i++)
            {
                RuntimeJoint j = _joints[i];
                if (j.Transform == null) continue;
                j.Transform.localRotation = j.InitialLocalRotation;
                float scale = j.Transform.lossyScale.y;
                Vector3 tail = j.Transform.position + (j.Transform.rotation * j.BoneAxis) * (j.BoneLength * scale);
                j.CurrentTail = tail;
                j.PrevTail = tail;
            }
            if (_rootTransform != null) _lastRootPos = _rootTransform.position;
        }

        public void Step(float deltaTime, bool enabled)
        {
            if (!_initialized || _joints.Count == 0 || _rootTransform == null) return;

            if (!enabled)
            {
                ResetToRest();
                return;
            }

            Vector3 rootPos = _rootTransform.position;
            if ((rootPos - _lastRootPos).sqrMagnitude > 2.25f)
            {
                ResetToRest();
                _lastRootPos = rootPos;
                return;
            }
            _lastRootPos = rootPos;

            float dt = Mathf.Clamp(deltaTime, 0.001f, 0.033f);
            float scale = Mathf.Max(0.01f, _rootTransform.lossyScale.y);

            for (int i = 0; i < _joints.Count; i++)
            {
                RuntimeJoint j = _joints[i];
                if (j.Transform == null || j.Parent == null) continue;

                float worldLen = j.BoneLength * scale;
                Quaternion worldRestRot = j.Parent.rotation * j.InitialLocalRotation;
                Vector3 worldRestDir = worldRestRot * j.BoneAxis;
                Vector3 headPos = j.Transform.position;

                Vector3 inertia = (j.CurrentTail - j.PrevTail) * (1f - j.DragForce);
                Vector3 stiffnessForce = worldRestDir * (j.Stiffness * dt * scale);
                Vector3 gravityForce = j.GravityDir * (j.GravityPower * dt * scale);

                Vector3 nextTail = j.CurrentTail + inertia + stiffnessForce + gravityForce;

                Vector3 dir = nextTail - headPos;
                if (dir.sqrMagnitude < 0.000001f) dir = worldRestDir;
                nextTail = headPos + dir.normalized * worldLen;

                float jointRadius = j.HitRadius * scale;
                for (int c = 0; c < j.Colliders.Count; c++)
                {
                    RuntimeCollider col = j.Colliders[c];
                    if (col.Node == null) continue;

                    float colScale = Mathf.Max(0.01f, col.Node.lossyScale.y);
                    float minDist = jointRadius + col.Radius * colScale;

                    Vector3 colCenter;
                    if (col.IsCapsule)
                    {
                        Vector3 p0 = col.Node.TransformPoint(col.Offset);
                        Vector3 p1 = col.Node.TransformPoint(col.Tail);
                        colCenter = ClosestPointOnSegment(p0, p1, nextTail);
                    }
                    else
                    {
                        colCenter = col.Node.TransformPoint(col.Offset);
                    }

                    Vector3 toTail = nextTail - colCenter;
                    float distSq = toTail.sqrMagnitude;
                    if (distSq < minDist * minDist && distSq > 0.0000001f)
                    {
                        Vector3 pushed = colCenter + toTail.normalized * minDist;
                        Vector3 pushedDir = pushed - headPos;
                        if (pushedDir.sqrMagnitude > 0.000001f)
                            nextTail = headPos + pushedDir.normalized * worldLen;
                    }
                }

                j.PrevTail = j.CurrentTail;
                j.CurrentTail = nextTail;

                Vector3 finalDir = (nextTail - headPos).normalized;
                Quaternion aimDelta = Quaternion.FromToRotation(worldRestDir, finalDir);
                j.Transform.rotation = aimDelta * worldRestRot;
            }
        }

        private static Vector3 ClosestPointOnSegment(Vector3 a, Vector3 b, Vector3 p)
        {
            Vector3 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            if (lenSq < 0.000001f) return a;
            float t = Mathf.Clamp01(Vector3.Dot(p - a, ab) / lenSq);
            return a + ab * t;
        }
    }
}
