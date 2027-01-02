using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace PhoebeChubbyPeakMod
{
    public class VrmModelAsset
    {
        public string SourcePath;
        public string ModelName;
        public bool IsVrm0;
        public JObject RootJson;
        public byte[] BinChunk;

        public Texture2D[] Textures;
        public MaterialBlueprint[] Materials;
        public MeshBlueprint[] Meshes;
        public NodeBlueprint[] Nodes;
        public SkinBlueprint[] Skins;
        public int[] SceneRootNodes;
        public Dictionary<string, int> HumanoidBoneNodes;
        public List<ExpressionBlueprint> Expressions;
        public List<SpringColliderBlueprint> SpringColliders;
        public List<int[]> SpringColliderGroups;
        public List<SpringChainBlueprint> SpringChains;

        public float RestHeight;
        public float RestHipHeight;
    }

    public class MaterialBlueprint
    {
        public string Name;
        public Material SharedMaterial;
        public Color BaseColor;
        public Color ShadeColor;
        public bool IsTransparent;
        public bool TransparentWithZWrite;
        public bool IsCutout;
        public float AlphaCutoff;
        public bool DoubleSided;
        public int RenderQueueOffset;
        public bool HasOutline;
        public float OutlineWidth;
        public Color OutlineColor;
        public Texture2D OutlineWidthMask;
    }

    public class MeshBlueprint
    {
        public string Name;
        public Mesh UnityMesh;
        public int[] PrimitiveMaterialIndices;
        public string[] MorphTargetNames;
    }

    public class NodeBlueprint
    {
        public int Index;
        public string Name;
        public int ParentIndex;
        public int[] Children;
        public Vector3 LocalPosition;
        public Quaternion LocalRotation;
        public Vector3 LocalScale;
        public int MeshIndex;
        public int SkinIndex;
    }

    public class SkinBlueprint
    {
        public string Name;
        public int[] JointNodes;
        public Matrix4x4[] BindPoses;
    }

    public class ExpressionMorphBind
    {
        public int NodeIndex;
        public int MorphIndex;
        public float Weight;
    }

    public class ExpressionMaterialColorBind
    {
        public int MaterialIndex;
        public string BindType;
        public Color TargetValue;
    }

    public class ExpressionBlueprint
    {
        public string Name;
        public bool IsCustom;
        public bool IsBinary;
        public List<ExpressionMorphBind> MorphBinds;
        public List<ExpressionMaterialColorBind> MaterialColorBinds;
    }

    public class SpringColliderBlueprint
    {
        public int NodeIndex;
        public bool IsCapsule;
        public Vector3 Offset;
        public Vector3 Tail;
        public float Radius;
    }

    public class SpringJointBlueprint
    {
        public int NodeIndex;
        public float HitRadius;
        public float Stiffness;
        public float GravityPower;
        public Vector3 GravityDir;
        public float DragForce;
    }

    public class SpringChainBlueprint
    {
        public string Name;
        public List<SpringJointBlueprint> Joints;
        public List<int> ColliderGroups;
        public int CenterNodeIndex;
    }

    public class VrmInstance
    {
        public VrmModelAsset Asset;
        public GameObject RootObject;
        public Transform[] NodeTransforms;
        public Dictionary<string, Transform> HumanoidBones;
        public Dictionary<string, Quaternion> RestWorldRotations;
        public Dictionary<string, Vector3> RestWorldPositions;
        public List<SkinnedMeshRenderer> AllRenderers;
        public List<SkinnedMeshRenderer> HeadRenderers;
        public List<SkinnedMeshRenderer> TorsoRenderers;
        public List<SkinnedMeshRenderer> LimbRenderers;
        public List<SkinnedMeshRenderer> LimbCapRenderers;
        public List<SkinnedMeshRenderer> HeadOutlineRenderers;
        public List<SkinnedMeshRenderer> TorsoOutlineRenderers;
        public List<SkinnedMeshRenderer> LimbOutlineRenderers;
        public List<SkinnedMeshRenderer> BodyRenderers;
        public Dictionary<int, List<SkinnedMeshRenderer>> NodeToRenderers;
        public Material[] InstanceMaterials;
        public Material[] InstanceOutlineMaterials;
        public List<Material> InstanceCapMaterials;
        public List<Color> CapBaseColors;
        public List<OutlineMeshEntry> OutlineMeshes;
    }

    public class OutlineMeshEntry
    {
        public Mesh Mesh;
        public Vector3[] BaseVerts;
        public Vector3[] SmoothNormals;
        public float[] BaseWidths;
    }

    public static class VrmLoader
    {
        private static readonly Dictionary<string, VrmModelAsset> Cache = new Dictionary<string, VrmModelAsset>(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> FailedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public static VrmModelAsset LoadAsset(string vrmPath)
        {
            if (string.IsNullOrEmpty(vrmPath) || !File.Exists(vrmPath))
            {
                Plugin.Log.LogError("[VrmLoader] VRM file not found: " + vrmPath);
                return null;
            }

            VrmModelAsset cached;
            if (Cache.TryGetValue(vrmPath, out cached) && cached != null)
            {
                return cached;
            }

            // Don't re-read and re-parse a broken file on every refresh tick.
            if (FailedPaths.Contains(vrmPath))
            {
                return null;
            }

            try
            {
                byte[] fileBytes = File.ReadAllBytes(vrmPath);
                VrmModelAsset asset = ParseGlb(fileBytes, vrmPath);
                if (asset != null)
                {
                    Cache[vrmPath] = asset;
                }
                else
                {
                    FailedPaths.Add(vrmPath);
                    Plugin.Log.LogError("[VrmLoader] Could not parse VRM '" + vrmPath + "'. It will not be retried until the game restarts.");
                }
                return asset;
            }
            catch (Exception ex)
            {
                FailedPaths.Add(vrmPath);
                Plugin.Log.LogError("[VrmLoader] Failed to parse VRM '" + vrmPath + "' (will not retry until restart): " + ex);
                return null;
            }
        }

        public static void ClearCache()
        {
            Cache.Clear();
            FailedPaths.Clear();
        }

        private static VrmModelAsset ParseGlb(byte[] data, string sourcePath)
        {
            if (data == null || data.Length < 20)
            {
                throw new Exception("File too small to be a valid GLB/VRM.");
            }

            using (MemoryStream ms = new MemoryStream(data))
            using (BinaryReader br = new BinaryReader(ms))
            {
                uint magic = br.ReadUInt32();
                if (magic != 0x46546C67u)
                {
                    throw new Exception("Invalid GLB magic header.");
                }
                uint version = br.ReadUInt32();
                if (version != 2u)
                {
                    throw new Exception("Unsupported glTF version: " + version);
                }
                uint totalLength = br.ReadUInt32();

                string jsonText = null;
                byte[] binChunk = null;

                while (ms.Position + 8 <= ms.Length && ms.Position < totalLength)
                {
                    uint chunkLen = br.ReadUInt32();
                    uint chunkType = br.ReadUInt32();
                    byte[] chunkBytes = br.ReadBytes((int)chunkLen);
                    if (chunkType == 0x4E4F534Au)
                    {
                        jsonText = Encoding.UTF8.GetString(chunkBytes);
                    }
                    else if (chunkType == 0x004E4942u)
                    {
                        binChunk = chunkBytes;
                    }
                }

                if (string.IsNullOrEmpty(jsonText))
                {
                    throw new Exception("GLB missing JSON chunk.");
                }

                JObject root = JObject.Parse(jsonText);
                VrmModelAsset asset = new VrmModelAsset();
                asset.SourcePath = sourcePath;
                asset.RootJson = root;
                asset.BinChunk = binChunk != null ? binChunk : new byte[0];
                asset.ModelName = Path.GetFileNameWithoutExtension(sourcePath);

                JObject ext = root["extensions"] as JObject;
                asset.IsVrm0 = (ext != null && ext["VRM"] != null && ext["VRMC_vrm"] == null);

                if (ext != null)
                {
                    JObject vrm1 = ext["VRMC_vrm"] as JObject;
                    if (vrm1 != null && vrm1["meta"] != null && vrm1["meta"]["name"] != null)
                    {
                        asset.ModelName = vrm1["meta"]["name"].Value<string>();
                    }
                    else if (ext["VRM"] != null && ext["VRM"]["meta"] != null && ext["VRM"]["meta"]["title"] != null)
                    {
                        asset.ModelName = ext["VRM"]["meta"]["title"].Value<string>();
                    }
                }

                LoadTextures(asset);
                LoadMaterials(asset);
                LoadNodes(asset);
                LoadSkins(asset);
                LoadMeshes(asset);
                LoadHumanoidBones(asset);
                LoadExpressions(asset);
                LoadSpringBones(asset);
                ComputeRestMetrics(asset);

                Plugin.Log.LogInfo(string.Format(
                    "[VrmLoader] Loaded '{0}' (VRM {1}): {2} nodes, {3} meshes, {4} materials, {5} humanoid bones, {6} expressions, {7} spring chains, restHeight={8:F2}m, hipHeight={9:F2}m",
                    asset.ModelName,
                    asset.IsVrm0 ? "0.x" : "1.0",
                    asset.Nodes.Length,
                    asset.Meshes.Length,
                    asset.Materials.Length,
                    asset.HumanoidBoneNodes.Count,
                    asset.Expressions.Count,
                    asset.SpringChains.Count,
                    asset.RestHeight,
                    asset.RestHipHeight));

                return asset;
            }
        }

        private static byte[] ReadBufferView(VrmModelAsset asset, int bufferViewIndex)
        {
            JArray bvs = asset.RootJson["bufferViews"] as JArray;
            JObject bv = (JObject)bvs[bufferViewIndex];
            int byteOffset = bv["byteOffset"] != null ? bv["byteOffset"].Value<int>() : 0;
            int byteLength = bv["byteLength"].Value<int>();
            byte[] result = new byte[byteLength];
            Buffer.BlockCopy(asset.BinChunk, byteOffset, result, 0, byteLength);
            return result;
        }

        private static void GetAccessorLayout(
            VrmModelAsset asset,
            int accessorIndex,
            out int offset,
            out int stride,
            out int count,
            out int componentType,
            out string typeName)
        {
            JArray accessors = asset.RootJson["accessors"] as JArray;
            JArray bufferViews = asset.RootJson["bufferViews"] as JArray;
            JObject acc = (JObject)accessors[accessorIndex];

            count = acc["count"].Value<int>();
            componentType = acc["componentType"].Value<int>();
            typeName = acc["type"].Value<string>();

            int bvIndex = acc["bufferView"].Value<int>();
            JObject bv = (JObject)bufferViews[bvIndex];

            int bvOffset = bv["byteOffset"] != null ? bv["byteOffset"].Value<int>() : 0;
            int accOffset = acc["byteOffset"] != null ? acc["byteOffset"].Value<int>() : 0;
            offset = bvOffset + accOffset;

            int elemSize = GetComponentSize(componentType) * GetTypeComponentCount(typeName);
            stride = bv["byteStride"] != null ? bv["byteStride"].Value<int>() : elemSize;
        }

        private static int GetComponentSize(int componentType)
        {
            switch (componentType)
            {
                case 5120:
                case 5121: return 1;
                case 5122:
                case 5123: return 2;
                case 5125:
                case 5126: return 4;
                default: return 4;
            }
        }

        private static int GetTypeComponentCount(string typeName)
        {
            switch (typeName)
            {
                case "SCALAR": return 1;
                case "VEC2": return 2;
                case "VEC3": return 3;
                case "VEC4": return 4;
                case "MAT4": return 16;
                default: return 1;
            }
        }

        private static Vector3[] ReadVec3Array(VrmModelAsset asset, int accessorIndex, bool convertCoord)
        {
            int offset, stride, count, compType;
            string typeName;
            GetAccessorLayout(asset, accessorIndex, out offset, out stride, out count, out compType, out typeName);

            Vector3[] arr = new Vector3[count];
            byte[] bin = asset.BinChunk;
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                float x = BitConverter.ToSingle(bin, p);
                float y = BitConverter.ToSingle(bin, p + 4);
                float z = BitConverter.ToSingle(bin, p + 8);
                arr[i] = convertCoord ? new Vector3(-x, y, z) : new Vector3(x, y, z);
            }
            return arr;
        }

        private static Vector2[] ReadVec2UvArray(VrmModelAsset asset, int accessorIndex)
        {
            int offset, stride, count, compType;
            string typeName;
            GetAccessorLayout(asset, accessorIndex, out offset, out stride, out count, out compType, out typeName);

            Vector2[] arr = new Vector2[count];
            byte[] bin = asset.BinChunk;
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                float u = BitConverter.ToSingle(bin, p);
                float v = BitConverter.ToSingle(bin, p + 4);
                arr[i] = new Vector2(u, 1f - v);
            }
            return arr;
        }

        private static int[] ReadIndicesArray(VrmModelAsset asset, int accessorIndex)
        {
            int offset, stride, count, compType;
            string typeName;
            GetAccessorLayout(asset, accessorIndex, out offset, out stride, out count, out compType, out typeName);

            int[] arr = new int[count];
            byte[] bin = asset.BinChunk;
            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                if (compType == 5123)
                {
                    arr[i] = BitConverter.ToUInt16(bin, p);
                }
                else if (compType == 5125)
                {
                    arr[i] = (int)BitConverter.ToUInt32(bin, p);
                }
                else
                {
                    arr[i] = bin[p];
                }
            }

            for (int i = 0; i + 2 < count; i += 3)
            {
                int tmp = arr[i + 1];
                arr[i + 1] = arr[i + 2];
                arr[i + 2] = tmp;
            }
            return arr;
        }

        private static BoneWeight[] ReadBoneWeights(VrmModelAsset asset, int jointsAccessor, int weightsAccessor)
        {
            int jOff, jStride, jCount, jType;
            string jTypeName;
            GetAccessorLayout(asset, jointsAccessor, out jOff, out jStride, out jCount, out jType, out jTypeName);

            int wOff, wStride, wCount, wType;
            string wTypeName;
            GetAccessorLayout(asset, weightsAccessor, out wOff, out wStride, out wCount, out wType, out wTypeName);

            int count = Math.Min(jCount, wCount);
            BoneWeight[] weights = new BoneWeight[count];
            byte[] bin = asset.BinChunk;

            for (int i = 0; i < count; i++)
            {
                int jp = jOff + i * jStride;
                int wp = wOff + i * wStride;

                int j0, j1, j2, j3;
                if (jType == 5121)
                {
                    j0 = bin[jp];
                    j1 = bin[jp + 1];
                    j2 = bin[jp + 2];
                    j3 = bin[jp + 3];
                }
                else if (jType == 5123)
                {
                    j0 = BitConverter.ToUInt16(bin, jp);
                    j1 = BitConverter.ToUInt16(bin, jp + 2);
                    j2 = BitConverter.ToUInt16(bin, jp + 4);
                    j3 = BitConverter.ToUInt16(bin, jp + 6);
                }
                else
                {
                    j0 = (int)BitConverter.ToUInt32(bin, jp);
                    j1 = (int)BitConverter.ToUInt32(bin, jp + 4);
                    j2 = (int)BitConverter.ToUInt32(bin, jp + 8);
                    j3 = (int)BitConverter.ToUInt32(bin, jp + 12);
                }

                float w0, w1, w2, w3;
                if (wType == 5126)
                {
                    w0 = BitConverter.ToSingle(bin, wp);
                    w1 = BitConverter.ToSingle(bin, wp + 4);
                    w2 = BitConverter.ToSingle(bin, wp + 8);
                    w3 = BitConverter.ToSingle(bin, wp + 12);
                }
                else if (wType == 5121)
                {
                    w0 = bin[wp] / 255f;
                    w1 = bin[wp + 1] / 255f;
                    w2 = bin[wp + 2] / 255f;
                    w3 = bin[wp + 3] / 255f;
                }
                else
                {
                    w0 = BitConverter.ToUInt16(bin, wp) / 65535f;
                    w1 = BitConverter.ToUInt16(bin, wp + 2) / 65535f;
                    w2 = BitConverter.ToUInt16(bin, wp + 4) / 65535f;
                    w3 = BitConverter.ToUInt16(bin, wp + 6) / 65535f;
                }

                float sum = w0 + w1 + w2 + w3;
                if (sum > 0.00001f)
                {
                    w0 /= sum;
                    w1 /= sum;
                    w2 /= sum;
                    w3 /= sum;
                }
                else
                {
                    w0 = 1f;
                    w1 = w2 = w3 = 0f;
                }

                BoneWeight bw = new BoneWeight();
                bw.boneIndex0 = j0;
                bw.boneIndex1 = j1;
                bw.boneIndex2 = j2;
                bw.boneIndex3 = j3;
                bw.weight0 = w0;
                bw.weight1 = w1;
                bw.weight2 = w2;
                bw.weight3 = w3;
                weights[i] = bw;
            }
            return weights;
        }

        private static Matrix4x4[] ReadMat4ArrayConverted(VrmModelAsset asset, int accessorIndex)
        {
            int offset, stride, count, compType;
            string typeName;
            GetAccessorLayout(asset, accessorIndex, out offset, out stride, out count, out compType, out typeName);

            Matrix4x4[] mats = new Matrix4x4[count];
            byte[] bin = asset.BinChunk;

            for (int i = 0; i < count; i++)
            {
                int p = offset + i * stride;
                Matrix4x4 m = new Matrix4x4();
                for (int col = 0; col < 4; col++)
                {
                    for (int row = 0; row < 4; row++)
                    {
                        m[row, col] = BitConverter.ToSingle(bin, p + (col * 4 + row) * 4);
                    }
                }
                m.m01 = -m.m01;
                m.m02 = -m.m02;
                m.m03 = -m.m03;
                m.m10 = -m.m10;
                m.m20 = -m.m20;
                m.m30 = -m.m30;
                mats[i] = m;
            }
            return mats;
        }

        private static void LoadTextures(VrmModelAsset asset)
        {
            JArray images = asset.RootJson["images"] as JArray;
            JArray textures = asset.RootJson["textures"] as JArray;
            JArray samplers = asset.RootJson["samplers"] as JArray;

            if (images == null || textures == null)
            {
                asset.Textures = new Texture2D[0];
                return;
            }

            Texture2D[] loadedImages = new Texture2D[images.Count];
            for (int i = 0; i < images.Count; i++)
            {
                JObject imgObj = (JObject)images[i];
                if (imgObj["bufferView"] == null) continue;
                int bvIdx = imgObj["bufferView"].Value<int>();
                byte[] imgBytes = ReadBufferView(asset, bvIdx);

                Texture2D tex = new Texture2D(2, 2, TextureFormat.RGBA32, true, false);
                tex.name = imgObj["name"] != null ? imgObj["name"].Value<string>() : ("Image_" + i);
                ImageConversion.LoadImage(tex, imgBytes, false);
                tex.anisoLevel = 4;
                loadedImages[i] = tex;
            }

            asset.Textures = new Texture2D[textures.Count];
            for (int i = 0; i < textures.Count; i++)
            {
                JObject texObj = (JObject)textures[i];
                int src = texObj["source"] != null ? texObj["source"].Value<int>() : -1;
                Texture2D tex = (src >= 0 && src < loadedImages.Length) ? loadedImages[src] : null;
                if (tex != null && samplers != null && texObj["sampler"] != null)
                {
                    int sampIdx = texObj["sampler"].Value<int>();
                    if (sampIdx >= 0 && sampIdx < samplers.Count)
                    {
                        JObject s = (JObject)samplers[sampIdx];
                        int wrapS = s["wrapS"] != null ? s["wrapS"].Value<int>() : 10497;
                        int wrapT = s["wrapT"] != null ? s["wrapT"].Value<int>() : 10497;
                        tex.wrapModeU = ConvertWrapMode(wrapS);
                        tex.wrapModeV = ConvertWrapMode(wrapT);
                        tex.filterMode = FilterMode.Bilinear;
                    }
                }
                asset.Textures[i] = tex;
            }
        }

        private static TextureWrapMode ConvertWrapMode(int glWrap)
        {
            if (glWrap == 33071) return TextureWrapMode.Clamp;
            if (glWrap == 33648) return TextureWrapMode.Mirror;
            return TextureWrapMode.Repeat;
        }

        public static Shader FindBestUrpLitShader()
        {
            string[] candidates = new string[]
            {
                "Universal Render Pipeline/Lit",
                "Universal Render Pipeline/Simple Lit",
                "Universal Render Pipeline/Unlit",
                "Standard",
                "Sprites/Default"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                Shader s = Shader.Find(candidates[i]);
                if (s != null) return s;
            }
            return null;
        }

        public static Shader FindBestUrpUnlitShader()
        {
            string[] candidates = new string[]
            {
                "Universal Render Pipeline/Unlit",
                "Universal Render Pipeline/Simple Lit",
                "Universal Render Pipeline/Lit",
                "Unlit/Texture",
                "Sprites/Default"
            };
            for (int i = 0; i < candidates.Length; i++)
            {
                Shader s = Shader.Find(candidates[i]);
                if (s != null) return s;
            }
            return null;
        }

        public static void ApplyShaderMode(Material mat, MaterialBlueprint bp, bool toonFlatShading)
        {
            if (mat == null || bp == null) return;
            Shader targetShader = toonFlatShading ? FindBestUrpUnlitShader() : FindBestUrpLitShader();
            if (targetShader != null && mat.shader != targetShader)
            {
                Texture mainTex = mat.HasProperty("_BaseMap") ? mat.GetTexture("_BaseMap")
                    : (mat.HasProperty("_MainTex") ? mat.GetTexture("_MainTex") : null);
                Color col = mat.HasProperty("_BaseColor") ? mat.GetColor("_BaseColor")
                    : (mat.HasProperty("_Color") ? mat.GetColor("_Color") : bp.BaseColor);

                mat.shader = targetShader;

                if (mainTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", mainTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", mainTex);
                }
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", col);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", col);
            }

            if (mat.HasProperty("_Smoothness")) mat.SetFloat("_Smoothness", 0.0f);
            if (mat.HasProperty("_Glossiness")) mat.SetFloat("_Glossiness", 0.0f);
            if (mat.HasProperty("_Metallic")) mat.SetFloat("_Metallic", 0.0f);
            if (mat.HasProperty("_SpecularHighlights")) mat.SetFloat("_SpecularHighlights", 0f);
            if (mat.HasProperty("_EnvironmentReflections")) mat.SetFloat("_EnvironmentReflections", 0f);
            mat.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            mat.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            mat.DisableKeyword("_EMISSION");
            if (mat.HasProperty("_EmissionColor")) mat.SetColor("_EmissionColor", Color.black);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", bp.DoubleSided ? (float)CullMode.Off : (float)CullMode.Back);
            ConfigureMaterialBlendMode(mat, bp);
        }

        private static void LoadMaterials(VrmModelAsset asset)
        {
            JArray mats = asset.RootJson["materials"] as JArray;
            if (mats == null)
            {
                asset.Materials = new MaterialBlueprint[0];
                return;
            }

            bool toonFlat = Plugin.CfgToonFlatShading == null || Plugin.CfgToonFlatShading.Value;
            Shader shader = toonFlat ? FindBestUrpUnlitShader() : FindBestUrpLitShader();
            if (shader == null)
            {
                Plugin.Log.LogError("[VrmLoader] Could not find any suitable Unity/URP shader!");
            }
            else
            {
                Plugin.Log.LogInfo("[VrmLoader] Using shader: " + shader.name);
            }

            asset.Materials = new MaterialBlueprint[mats.Count];
            for (int i = 0; i < mats.Count; i++)
            {
                JObject mObj = (JObject)mats[i];
                MaterialBlueprint bp = new MaterialBlueprint();
                bp.Name = mObj["name"] != null ? mObj["name"].Value<string>() : ("Material_" + i);
                bp.DoubleSided = mObj["doubleSided"] != null && mObj["doubleSided"].Value<bool>();

                string alphaMode = mObj["alphaMode"] != null ? mObj["alphaMode"].Value<string>() : "OPAQUE";
                bp.IsTransparent = string.Equals(alphaMode, "BLEND", StringComparison.OrdinalIgnoreCase);
                bp.IsCutout = string.Equals(alphaMode, "MASK", StringComparison.OrdinalIgnoreCase);
                bp.AlphaCutoff = mObj["alphaCutoff"] != null ? mObj["alphaCutoff"].Value<float>() : 0.5f;

                bp.BaseColor = Color.white;
                bp.ShadeColor = Color.white;
                bp.HasOutline = false;
                bp.OutlineWidth = 0f;
                bp.OutlineColor = new Color(0.10f, 0.06f, 0.04f, 1f);
                Texture2D baseTex = null;

                JObject pbr = mObj["pbrMetallicRoughness"] as JObject;
                if (pbr != null)
                {
                    JArray bcf = pbr["baseColorFactor"] as JArray;
                    if (bcf != null && bcf.Count >= 4)
                    {
                        bp.BaseColor = new Color(
                            bcf[0].Value<float>(),
                            bcf[1].Value<float>(),
                            bcf[2].Value<float>(),
                            bcf[3].Value<float>());
                    }

                    JObject bct = pbr["baseColorTexture"] as JObject;
                    if (bct != null && bct["index"] != null)
                    {
                        int texIdx = bct["index"].Value<int>();
                        if (texIdx >= 0 && texIdx < asset.Textures.Length)
                        {
                            baseTex = asset.Textures[texIdx];
                        }
                    }
                }

                JObject mExt = mObj["extensions"] as JObject;
                if (mExt != null)
                {
                    JObject mtoon = mExt["VRMC_materials_mtoon"] as JObject;
                    if (mtoon != null)
                    {
                        if (mtoon["transparentWithZWrite"] != null)
                            bp.TransparentWithZWrite = mtoon["transparentWithZWrite"].Value<bool>();
                        if (mtoon["renderQueueOffsetNumber"] != null)
                            bp.RenderQueueOffset = mtoon["renderQueueOffsetNumber"].Value<int>();
                        JArray scf = mtoon["shadeColorFactor"] as JArray;
                        if (scf != null && scf.Count >= 3)
                            bp.ShadeColor = new Color(scf[0].Value<float>(), scf[1].Value<float>(), scf[2].Value<float>(), 1f);

                        string outlineMode = mtoon["outlineWidthMode"] != null ? mtoon["outlineWidthMode"].Value<string>() : "none";
                        float outlineFactor = mtoon["outlineWidthFactor"] != null ? mtoon["outlineWidthFactor"].Value<float>() : 0f;
                        if (!string.Equals(outlineMode, "none", StringComparison.OrdinalIgnoreCase) && outlineFactor > 0.0001f)
                        {
                            bp.HasOutline = true;
                            bp.OutlineWidth = outlineFactor;

                            JArray ocf = mtoon["outlineColorFactor"] as JArray;
                            if (ocf != null && ocf.Count >= 3)
                            {
                                float r = ocf[0].Value<float>();
                                float g = ocf[1].Value<float>();
                                float b = ocf[2].Value<float>();
                                // Give pure black [0,0,0] a subtle dark espresso ink tone like Pic 1
                                if (r + g + b < 0.02f)
                                {
                                    bp.OutlineColor = new Color(0.11f, 0.06f, 0.04f, 1f);
                                }
                                else
                                {
                                    bp.OutlineColor = new Color(r, g, b, 1f);
                                }
                            }

                            JObject omt = mtoon["outlineWidthMultiplyTexture"] as JObject;
                            if (omt != null && omt["index"] != null)
                            {
                                int oTexIdx = omt["index"].Value<int>();
                                if (oTexIdx >= 0 && oTexIdx < asset.Textures.Length)
                                {
                                    bp.OutlineWidthMask = asset.Textures[oTexIdx];
                                }
                            }
                        }
                    }
                }

                Material mat = new Material(shader != null ? shader : Shader.Find("Hidden/InternalErrorShader"));
                mat.name = bp.Name;

                if (baseTex != null)
                {
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", baseTex);
                    if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", baseTex);
                }

                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", bp.BaseColor);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", bp.BaseColor);

                ApplyShaderMode(mat, bp, toonFlat);
                bp.SharedMaterial = mat;
                asset.Materials[i] = bp;
            }
        }

        private static void ConfigureMaterialBlendMode(Material mat, MaterialBlueprint bp)
        {
            if (bp.IsTransparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)BlendMode.One);
                if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", bp.TransparentWithZWrite ? 1f : 0f);
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "Transparent");
                int extraQueue = string.Equals(bp.Name, "bq", StringComparison.OrdinalIgnoreCase) ? 5 : 0;
                mat.renderQueue = (int)RenderQueue.Transparent + bp.RenderQueueOffset + extraQueue;
            }
            else if (bp.IsCutout)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 1f);
                if (mat.HasProperty("_Cutoff")) mat.SetFloat("_Cutoff", bp.AlphaCutoff);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.EnableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "TransparentCutout");
                mat.renderQueue = (int)RenderQueue.AlphaTest + bp.RenderQueueOffset;
            }
            else
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.One);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.Zero);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                if (mat.HasProperty("_AlphaClip")) mat.SetFloat("_AlphaClip", 0f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.DisableKeyword("_ALPHATEST_ON");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry + bp.RenderQueueOffset;
            }
        }

        private static void LoadNodes(VrmModelAsset asset)
        {
            JArray nodes = asset.RootJson["nodes"] as JArray;
            if (nodes == null)
            {
                asset.Nodes = new NodeBlueprint[0];
                asset.SceneRootNodes = new int[0];
                return;
            }

            asset.Nodes = new NodeBlueprint[nodes.Count];
            for (int i = 0; i < nodes.Count; i++)
            {
                JObject n = (JObject)nodes[i];
                NodeBlueprint bp = new NodeBlueprint();
                bp.Index = i;
                bp.Name = n["name"] != null ? n["name"].Value<string>() : ("Node_" + i);
                bp.ParentIndex = -1;
                bp.MeshIndex = n["mesh"] != null ? n["mesh"].Value<int>() : -1;
                bp.SkinIndex = n["skin"] != null ? n["skin"].Value<int>() : -1;

                bp.LocalPosition = Vector3.zero;
                bp.LocalRotation = Quaternion.identity;
                bp.LocalScale = Vector3.one;

                if (n["matrix"] != null)
                {
                    JArray mArr = (JArray)n["matrix"];
                    Matrix4x4 m = new Matrix4x4();
                    for (int col = 0; col < 4; col++)
                    {
                        for (int row = 0; row < 4; row++)
                        {
                            m[row, col] = mArr[col * 4 + row].Value<float>();
                        }
                    }
                    m.m01 = -m.m01; m.m02 = -m.m02; m.m03 = -m.m03;
                    m.m10 = -m.m10; m.m20 = -m.m20; m.m30 = -m.m30;
                    bp.LocalPosition = m.GetColumn(3);
                    bp.LocalScale = new Vector3(
                        m.GetColumn(0).magnitude,
                        m.GetColumn(1).magnitude,
                        m.GetColumn(2).magnitude);
                    bp.LocalRotation = m.rotation;
                }
                else
                {
                    JArray t = n["translation"] as JArray;
                    if (t != null && t.Count >= 3)
                    {
                        bp.LocalPosition = new Vector3(-t[0].Value<float>(), t[1].Value<float>(), t[2].Value<float>());
                    }

                    JArray r = n["rotation"] as JArray;
                    if (r != null && r.Count >= 4)
                    {
                        bp.LocalRotation = new Quaternion(
                            r[0].Value<float>(),
                            -r[1].Value<float>(),
                            -r[2].Value<float>(),
                            r[3].Value<float>());
                    }

                    JArray s = n["scale"] as JArray;
                    if (s != null && s.Count >= 3)
                    {
                        bp.LocalScale = new Vector3(s[0].Value<float>(), s[1].Value<float>(), s[2].Value<float>());
                    }
                }

                JArray ch = n["children"] as JArray;
                if (ch != null)
                {
                    bp.Children = new int[ch.Count];
                    for (int c = 0; c < ch.Count; c++)
                    {
                        bp.Children[c] = ch[c].Value<int>();
                    }
                }
                else
                {
                    bp.Children = new int[0];
                }

                asset.Nodes[i] = bp;
            }

            for (int i = 0; i < asset.Nodes.Length; i++)
            {
                int[] children = asset.Nodes[i].Children;
                for (int c = 0; c < children.Length; c++)
                {
                    int childIdx = children[c];
                    if (childIdx >= 0 && childIdx < asset.Nodes.Length)
                    {
                        asset.Nodes[childIdx].ParentIndex = i;
                    }
                }
            }

            List<int> roots = new List<int>();
            JArray scenes = asset.RootJson["scenes"] as JArray;
            int sceneIdx = asset.RootJson["scene"] != null ? asset.RootJson["scene"].Value<int>() : 0;
            if (scenes != null && sceneIdx >= 0 && sceneIdx < scenes.Count)
            {
                JArray sceneNodes = scenes[sceneIdx]["nodes"] as JArray;
                if (sceneNodes != null)
                {
                    for (int i = 0; i < sceneNodes.Count; i++)
                    {
                        roots.Add(sceneNodes[i].Value<int>());
                    }
                }
            }
            if (roots.Count == 0)
            {
                for (int i = 0; i < asset.Nodes.Length; i++)
                {
                    if (asset.Nodes[i].ParentIndex < 0) roots.Add(i);
                }
            }
            asset.SceneRootNodes = roots.ToArray();
        }

        private static void LoadSkins(VrmModelAsset asset)
        {
            JArray skins = asset.RootJson["skins"] as JArray;
            if (skins == null)
            {
                asset.Skins = new SkinBlueprint[0];
                return;
            }

            asset.Skins = new SkinBlueprint[skins.Count];
            for (int i = 0; i < skins.Count; i++)
            {
                JObject s = (JObject)skins[i];
                SkinBlueprint bp = new SkinBlueprint();
                bp.Name = s["name"] != null ? s["name"].Value<string>() : ("Skin_" + i);

                JArray joints = s["joints"] as JArray;
                bp.JointNodes = new int[joints.Count];
                for (int j = 0; j < joints.Count; j++)
                {
                    bp.JointNodes[j] = joints[j].Value<int>();
                }

                if (s["inverseBindMatrices"] != null)
                {
                    bp.BindPoses = ReadMat4ArrayConverted(asset, s["inverseBindMatrices"].Value<int>());
                }
                else
                {
                    bp.BindPoses = new Matrix4x4[bp.JointNodes.Length];
                    for (int j = 0; j < bp.BindPoses.Length; j++) bp.BindPoses[j] = Matrix4x4.identity;
                }
                asset.Skins[i] = bp;
            }
        }

        private static void LoadMeshes(VrmModelAsset asset)
        {
            JArray meshes = asset.RootJson["meshes"] as JArray;
            if (meshes == null)
            {
                asset.Meshes = new MeshBlueprint[0];
                return;
            }

            asset.Meshes = new MeshBlueprint[meshes.Count];
            for (int mIdx = 0; mIdx < meshes.Count; mIdx++)
            {
                JObject mObj = (JObject)meshes[mIdx];
                MeshBlueprint bp = new MeshBlueprint();
                bp.Name = mObj["name"] != null ? mObj["name"].Value<string>() : ("Mesh_" + mIdx);

                JArray prims = mObj["primitives"] as JArray;
                List<Vector3> allVerts = new List<Vector3>();
                List<Vector3> allNormals = new List<Vector3>();
                List<Vector2> allUvs = new List<Vector2>();
                List<BoneWeight> allWeights = new List<BoneWeight>();
                List<int[]> submeshTris = new List<int[]>();
                List<int> submeshMatIndices = new List<int>();

                bool hasAnyWeights = false;
                bool hasAnyNormals = false;
                int maxTargets = 0;

                int[] primBaseVert = new int[prims.Count];
                int[] primVertCount = new int[prims.Count];

                for (int p = 0; p < prims.Count; p++)
                {
                    JObject prim = (JObject)prims[p];
                    JObject attrs = (JObject)prim["attributes"];

                    primBaseVert[p] = allVerts.Count;

                    Vector3[] pos = ReadVec3Array(asset, attrs["POSITION"].Value<int>(), true);
                    primVertCount[p] = pos.Length;
                    allVerts.AddRange(pos);

                    if (attrs["NORMAL"] != null)
                    {
                        hasAnyNormals = true;
                        allNormals.AddRange(ReadVec3Array(asset, attrs["NORMAL"].Value<int>(), true));
                    }
                    else
                    {
                        for (int k = 0; k < pos.Length; k++) allNormals.Add(Vector3.up);
                    }

                    if (attrs["TEXCOORD_0"] != null)
                    {
                        allUvs.AddRange(ReadVec2UvArray(asset, attrs["TEXCOORD_0"].Value<int>()));
                    }
                    else
                    {
                        for (int k = 0; k < pos.Length; k++) allUvs.Add(Vector2.zero);
                    }

                    if (attrs["JOINTS_0"] != null && attrs["WEIGHTS_0"] != null)
                    {
                        hasAnyWeights = true;
                        allWeights.AddRange(ReadBoneWeights(asset, attrs["JOINTS_0"].Value<int>(), attrs["WEIGHTS_0"].Value<int>()));
                    }
                    else
                    {
                        for (int k = 0; k < pos.Length; k++) allWeights.Add(new BoneWeight());
                    }

                    int[] tris;
                    if (prim["indices"] != null)
                    {
                        tris = ReadIndicesArray(asset, prim["indices"].Value<int>());
                    }
                    else
                    {
                        tris = new int[pos.Length];
                        for (int k = 0; k < pos.Length; k++) tris[k] = k;
                        for (int k = 0; k + 2 < tris.Length; k += 3)
                        {
                            int tmp = tris[k + 1];
                            tris[k + 1] = tris[k + 2];
                            tris[k + 2] = tmp;
                        }
                    }

                    int baseV = primBaseVert[p];
                    if (baseV != 0)
                    {
                        for (int t = 0; t < tris.Length; t++) tris[t] += baseV;
                    }
                    submeshTris.Add(tris);
                    submeshMatIndices.Add(prim["material"] != null ? prim["material"].Value<int>() : 0);

                    JArray targets = prim["targets"] as JArray;
                    if (targets != null && targets.Count > maxTargets)
                    {
                        maxTargets = targets.Count;
                    }
                }

                Mesh mesh = new Mesh();
                mesh.name = bp.Name;
                if (allVerts.Count > 65535)
                {
                    mesh.indexFormat = IndexFormat.UInt32;
                }
                mesh.vertices = allVerts.ToArray();
                if (hasAnyNormals) mesh.normals = allNormals.ToArray();
                mesh.uv = allUvs.ToArray();
                if (hasAnyWeights) mesh.boneWeights = allWeights.ToArray();

                mesh.subMeshCount = submeshTris.Count;
                for (int s = 0; s < submeshTris.Count; s++)
                {
                    mesh.SetTriangles(submeshTris[s], s);
                }
                if (!hasAnyNormals) mesh.RecalculateNormals();

                string[] targetNames = new string[maxTargets];
                JArray jsonTargetNames = null;
                if (mObj["extras"] != null && mObj["extras"]["targetNames"] != null)
                {
                    jsonTargetNames = mObj["extras"]["targetNames"] as JArray;
                }
                for (int t = 0; t < maxTargets; t++)
                {
                    string tName = (jsonTargetNames != null && t < jsonTargetNames.Count)
                        ? jsonTargetNames[t].Value<string>()
                        : ("Morph_" + t);
                    for (int prev = 0; prev < t; prev++)
                    {
                        if (targetNames[prev] == tName)
                        {
                            tName = tName + "_" + t;
                            break;
                        }
                    }
                    targetNames[t] = tName;

                    Vector3[] deltaVerts = new Vector3[allVerts.Count];
                    Vector3[] deltaNormals = new Vector3[allVerts.Count];
                    bool hasDeltaNormals = false;

                    for (int p = 0; p < prims.Count; p++)
                    {
                        JObject prim = (JObject)prims[p];
                        JArray targets = prim["targets"] as JArray;
                        if (targets == null || t >= targets.Count) continue;
                        JObject targ = (JObject)targets[t];
                        int baseV = primBaseVert[p];

                        if (targ["POSITION"] != null)
                        {
                            Vector3[] dPos = ReadVec3Array(asset, targ["POSITION"].Value<int>(), true);
                            int len = Math.Min(dPos.Length, primVertCount[p]);
                            for (int k = 0; k < len; k++) deltaVerts[baseV + k] = dPos[k];
                        }
                        if (targ["NORMAL"] != null)
                        {
                            hasDeltaNormals = true;
                            Vector3[] dNorm = ReadVec3Array(asset, targ["NORMAL"].Value<int>(), true);
                            int len = Math.Min(dNorm.Length, primVertCount[p]);
                            for (int k = 0; k < len; k++) deltaNormals[baseV + k] = dNorm[k];
                        }
                    }

                    mesh.AddBlendShapeFrame(tName, 100f, deltaVerts, hasDeltaNormals ? deltaNormals : null, null);
                }

                mesh.RecalculateBounds();
                bp.UnityMesh = mesh;
                bp.PrimitiveMaterialIndices = submeshMatIndices.ToArray();
                bp.MorphTargetNames = targetNames;
                asset.Meshes[mIdx] = bp;
            }
        }

        private static void LoadHumanoidBones(VrmModelAsset asset)
        {
            asset.HumanoidBoneNodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            JObject ext = asset.RootJson["extensions"] as JObject;
            if (ext == null) return;

            JObject vrm1 = ext["VRMC_vrm"] as JObject;
            if (vrm1 != null && vrm1["humanoid"] != null && vrm1["humanoid"]["humanBones"] != null)
            {
                JObject hb = vrm1["humanoid"]["humanBones"] as JObject;
                if (hb != null)
                {
                    foreach (JProperty prop in hb.Properties())
                    {
                        if (prop.Value != null && prop.Value["node"] != null)
                        {
                            asset.HumanoidBoneNodes[prop.Name] = prop.Value["node"].Value<int>();
                        }
                    }
                }
                return;
            }

            JObject vrm0 = ext["VRM"] as JObject;
            if (vrm0 != null && vrm0["humanoid"] != null && vrm0["humanoid"]["humanBones"] != null)
            {
                JArray hbArr = vrm0["humanoid"]["humanBones"] as JArray;
                if (hbArr != null)
                {
                    for (int i = 0; i < hbArr.Count; i++)
                    {
                        JObject entry = (JObject)hbArr[i];
                        if (entry["bone"] != null && entry["node"] != null)
                        {
                            asset.HumanoidBoneNodes[entry["bone"].Value<string>()] = entry["node"].Value<int>();
                        }
                    }
                }
            }
        }

        private static void LoadExpressions(VrmModelAsset asset)
        {
            asset.Expressions = new List<ExpressionBlueprint>();
            JObject ext = asset.RootJson["extensions"] as JObject;
            if (ext == null) return;

            JObject vrm1 = ext["VRMC_vrm"] as JObject;
            if (vrm1 != null && vrm1["expressions"] != null)
            {
                JObject exprs = vrm1["expressions"] as JObject;
                ParseVrm1ExpressionGroup(exprs["preset"] as JObject, false, asset.Expressions);
                ParseVrm1ExpressionGroup(exprs["custom"] as JObject, true, asset.Expressions);
            }
        }

        private static void ParseVrm1ExpressionGroup(JObject group, bool isCustom, List<ExpressionBlueprint> list)
        {
            if (group == null) return;
            foreach (JProperty prop in group.Properties())
            {
                JObject val = prop.Value as JObject;
                if (val == null) continue;

                ExpressionBlueprint bp = new ExpressionBlueprint();
                bp.Name = prop.Name;
                bp.IsCustom = isCustom;
                bp.IsBinary = val["isBinary"] != null && val["isBinary"].Value<bool>();
                bp.MorphBinds = new List<ExpressionMorphBind>();
                bp.MaterialColorBinds = new List<ExpressionMaterialColorBind>();

                JArray morphs = val["morphTargetBinds"] as JArray;
                if (morphs != null)
                {
                    for (int i = 0; i < morphs.Count; i++)
                    {
                        JObject mb = (JObject)morphs[i];
                        ExpressionMorphBind bind = new ExpressionMorphBind();
                        bind.NodeIndex = mb["node"].Value<int>();
                        bind.MorphIndex = mb["index"].Value<int>();
                        bind.Weight = mb["weight"] != null ? mb["weight"].Value<float>() : 1f;
                        bp.MorphBinds.Add(bind);
                    }
                }

                JArray matBinds = val["materialColorBinds"] as JArray;
                if (matBinds != null)
                {
                    for (int i = 0; i < matBinds.Count; i++)
                    {
                        JObject cb = (JObject)matBinds[i];
                        ExpressionMaterialColorBind bind = new ExpressionMaterialColorBind();
                        bind.MaterialIndex = cb["material"].Value<int>();
                        bind.BindType = cb["type"] != null ? cb["type"].Value<string>() : "color";
                        JArray tv = cb["targetValue"] as JArray;
                        if (tv != null && tv.Count >= 4)
                        {
                            bind.TargetValue = new Color(
                                tv[0].Value<float>(),
                                tv[1].Value<float>(),
                                tv[2].Value<float>(),
                                tv[3].Value<float>());
                        }
                        else
                        {
                            bind.TargetValue = Color.white;
                        }
                        bp.MaterialColorBinds.Add(bind);
                    }
                }

                list.Add(bp);
            }
        }

        private static void LoadSpringBones(VrmModelAsset asset)
        {
            asset.SpringColliders = new List<SpringColliderBlueprint>();
            asset.SpringColliderGroups = new List<int[]>();
            asset.SpringChains = new List<SpringChainBlueprint>();

            JObject ext = asset.RootJson["extensions"] as JObject;
            if (ext == null) return;

            JObject sb = ext["VRMC_springBone"] as JObject;
            if (sb == null) return;

            JArray colliders = sb["colliders"] as JArray;
            if (colliders != null)
            {
                for (int i = 0; i < colliders.Count; i++)
                {
                    JObject c = (JObject)colliders[i];
                    SpringColliderBlueprint cbp = new SpringColliderBlueprint();
                    cbp.NodeIndex = c["node"].Value<int>();
                    JObject shape = c["shape"] as JObject;
                    if (shape != null)
                    {
                        if (shape["sphere"] != null)
                        {
                            JObject sp = (JObject)shape["sphere"];
                            cbp.IsCapsule = false;
                            cbp.Radius = sp["radius"] != null ? sp["radius"].Value<float>() : 0.05f;
                            cbp.Offset = ReadJsonVec3Converted(sp["offset"] as JArray, Vector3.zero);
                        }
                        else if (shape["capsule"] != null)
                        {
                            JObject cap = (JObject)shape["capsule"];
                            cbp.IsCapsule = true;
                            cbp.Radius = cap["radius"] != null ? cap["radius"].Value<float>() : 0.05f;
                            cbp.Offset = ReadJsonVec3Converted(cap["offset"] as JArray, Vector3.zero);
                            cbp.Tail = ReadJsonVec3Converted(cap["tail"] as JArray, Vector3.zero);
                        }
                    }
                    asset.SpringColliders.Add(cbp);
                }
            }

            JArray groups = sb["colliderGroups"] as JArray;
            if (groups != null)
            {
                for (int i = 0; i < groups.Count; i++)
                {
                    JObject g = (JObject)groups[i];
                    JArray ids = g["colliders"] as JArray;
                    if (ids != null)
                    {
                        int[] arr = new int[ids.Count];
                        for (int k = 0; k < ids.Count; k++) arr[k] = ids[k].Value<int>();
                        asset.SpringColliderGroups.Add(arr);
                    }
                    else
                    {
                        asset.SpringColliderGroups.Add(new int[0]);
                    }
                }
            }

            JArray springs = sb["springs"] as JArray;
            if (springs != null)
            {
                for (int i = 0; i < springs.Count; i++)
                {
                    JObject sp = (JObject)springs[i];
                    SpringChainBlueprint chain = new SpringChainBlueprint();
                    chain.Name = sp["name"] != null ? sp["name"].Value<string>() : ("Spring_" + i);
                    chain.CenterNodeIndex = sp["center"] != null ? sp["center"].Value<int>() : -1;
                    chain.Joints = new List<SpringJointBlueprint>();
                    chain.ColliderGroups = new List<int>();

                    JArray jArr = sp["joints"] as JArray;
                    if (jArr != null)
                    {
                        for (int j = 0; j < jArr.Count; j++)
                        {
                            JObject jo = (JObject)jArr[j];
                            SpringJointBlueprint jbp = new SpringJointBlueprint();
                            jbp.NodeIndex = jo["node"].Value<int>();
                            jbp.HitRadius = jo["hitRadius"] != null ? jo["hitRadius"].Value<float>() : 0.02f;
                            jbp.Stiffness = jo["stiffness"] != null ? jo["stiffness"].Value<float>() : 1.0f;
                            jbp.GravityPower = jo["gravityPower"] != null ? jo["gravityPower"].Value<float>() : 0.0f;
                            jbp.GravityDir = ReadJsonVec3Converted(jo["gravityDir"] as JArray, Vector3.down);
                            if (jbp.GravityDir.sqrMagnitude < 0.0001f) jbp.GravityDir = Vector3.down;
                            jbp.DragForce = jo["dragForce"] != null ? jo["dragForce"].Value<float>() : 0.5f;
                            chain.Joints.Add(jbp);
                        }
                    }

                    JArray cgArr = sp["colliderGroups"] as JArray;
                    if (cgArr != null)
                    {
                        for (int k = 0; k < cgArr.Count; k++) chain.ColliderGroups.Add(cgArr[k].Value<int>());
                    }

                    if (chain.Joints.Count > 0) asset.SpringChains.Add(chain);
                }
            }
        }

        private static Vector3 ReadJsonVec3Converted(JArray arr, Vector3 fallback)
        {
            if (arr == null || arr.Count < 3) return fallback;
            return new Vector3(-arr[0].Value<float>(), arr[1].Value<float>(), arr[2].Value<float>());
        }

        private static void ComputeRestMetrics(VrmModelAsset asset)
        {
            float minY = float.MaxValue;
            float maxY = float.MinValue;
            for (int i = 0; i < asset.Meshes.Length; i++)
            {
                Bounds b = asset.Meshes[i].UnityMesh.bounds;
                if (b.min.y < minY) minY = b.min.y;
                if (b.max.y > maxY) maxY = b.max.y;
            }
            asset.RestHeight = (minY < maxY && minY < 100f) ? (maxY - minY) : 1.0f;

            int hipIdx;
            if (asset.HumanoidBoneNodes.TryGetValue("hips", out hipIdx))
            {
                Vector3 pos = Vector3.zero;
                int cur = hipIdx;
                int guard = 0;
                while (cur >= 0 && cur < asset.Nodes.Length && guard < 32)
                {
                    pos += asset.Nodes[cur].LocalPosition;
                    cur = asset.Nodes[cur].ParentIndex;
                    guard++;
                }
                asset.RestHipHeight = pos.y - (minY < 100f ? minY : 0f);
            }
            else
            {
                asset.RestHipHeight = asset.RestHeight * 0.45f;
            }
        }

        public static VrmInstance Instantiate(VrmModelAsset asset, Transform parent)
        {
            VrmInstance inst = new VrmInstance();
            inst.Asset = asset;
            inst.RootObject = new GameObject("VRM_" + asset.ModelName);
            if (parent != null) inst.RootObject.transform.SetParent(parent, false);
            inst.RootObject.transform.localPosition = Vector3.zero;
            inst.RootObject.transform.localRotation = Quaternion.identity;
            inst.RootObject.transform.localScale = Vector3.one;

            inst.InstanceMaterials = new Material[asset.Materials.Length];
            inst.InstanceOutlineMaterials = new Material[asset.Materials.Length];
            Shader outlineShader = FindBestUrpUnlitShader();
            if (outlineShader == null) outlineShader = FindBestUrpLitShader();

            for (int i = 0; i < asset.Materials.Length; i++)
            {
                MaterialBlueprint mbp = asset.Materials[i];
                inst.InstanceMaterials[i] = new Material(mbp.SharedMaterial);
                if (mbp.HasOutline && outlineShader != null)
                {
                    inst.InstanceOutlineMaterials[i] = CreateOutlineMaterial(outlineShader, mbp);
                }
            }

            inst.NodeTransforms = new Transform[asset.Nodes.Length];
            for (int i = 0; i < asset.Nodes.Length; i++)
            {
                GameObject go = new GameObject(asset.Nodes[i].Name);
                inst.NodeTransforms[i] = go.transform;
            }

            for (int i = 0; i < asset.Nodes.Length; i++)
            {
                NodeBlueprint nb = asset.Nodes[i];
                Transform t = inst.NodeTransforms[i];
                if (nb.ParentIndex >= 0 && nb.ParentIndex < inst.NodeTransforms.Length)
                    t.SetParent(inst.NodeTransforms[nb.ParentIndex], false);
                else
                    t.SetParent(inst.RootObject.transform, false);
                t.localPosition = nb.LocalPosition;
                t.localRotation = nb.LocalRotation;
                t.localScale = nb.LocalScale;
            }

            if (asset.IsVrm0)
            {
                for (int i = 0; i < asset.SceneRootNodes.Length; i++)
                {
                    int rIdx = asset.SceneRootNodes[i];
                    if (rIdx >= 0 && rIdx < inst.NodeTransforms.Length)
                    {
                        inst.NodeTransforms[rIdx].localRotation = Quaternion.Euler(0f, 180f, 0f) * inst.NodeTransforms[rIdx].localRotation;
                    }
                }
            }

            inst.HumanoidBones = new Dictionary<string, Transform>(StringComparer.OrdinalIgnoreCase);
            inst.RestWorldRotations = new Dictionary<string, Quaternion>(StringComparer.OrdinalIgnoreCase);
            inst.RestWorldPositions = new Dictionary<string, Vector3>(StringComparer.OrdinalIgnoreCase);

            foreach (KeyValuePair<string, int> kvp in asset.HumanoidBoneNodes)
            {
                if (kvp.Value >= 0 && kvp.Value < inst.NodeTransforms.Length)
                {
                    Transform boneT = inst.NodeTransforms[kvp.Value];
                    inst.HumanoidBones[kvp.Key] = boneT;
                    inst.RestWorldRotations[kvp.Key] = Quaternion.Inverse(inst.RootObject.transform.rotation) * boneT.rotation;
                    inst.RestWorldPositions[kvp.Key] = inst.RootObject.transform.InverseTransformPoint(boneT.position);
                }
            }

            HashSet<int> headNodeSet = new HashSet<int>();
            int headIdx;
            if (asset.HumanoidBoneNodes.TryGetValue("head", out headIdx)) CollectSubtree(asset, headIdx, headNodeSet);
            int neckIdx;
            if (asset.HumanoidBoneNodes.TryGetValue("neck", out neckIdx)) headNodeSet.Add(neckIdx);

            // Build per-limb node sets (arms from lowerArm down + legs from lowerLeg down)
            // and clean cut planes in bind space so first-person arms & legs have smooth circular cuts
            // with watertight end-caps (no jagged shoulder seam or hollow dark interior!).
            HashSet<int> leftArmNodes = BuildLimbSubtree(asset, "leftLowerArm", "leftUpperArm");
            HashSet<int> rightArmNodes = BuildLimbSubtree(asset, "rightLowerArm", "rightUpperArm");
            HashSet<int> leftLegNodes = BuildLimbSubtree(asset, "leftLowerLeg", "leftUpperLeg");
            HashSet<int> rightLegNodes = BuildLimbSubtree(asset, "rightLowerLeg", "rightUpperLeg");

            LimbCutSpec[] limbCuts = BuildLimbCutSpecs(inst, leftArmNodes, rightArmNodes, leftLegNodes, rightLegNodes);

            inst.AllRenderers = new List<SkinnedMeshRenderer>();
            inst.HeadRenderers = new List<SkinnedMeshRenderer>();
            inst.TorsoRenderers = new List<SkinnedMeshRenderer>();
            inst.LimbRenderers = new List<SkinnedMeshRenderer>();
            inst.LimbCapRenderers = new List<SkinnedMeshRenderer>();
            inst.HeadOutlineRenderers = new List<SkinnedMeshRenderer>();
            inst.TorsoOutlineRenderers = new List<SkinnedMeshRenderer>();
            inst.LimbOutlineRenderers = new List<SkinnedMeshRenderer>();
            inst.BodyRenderers = new List<SkinnedMeshRenderer>();
            inst.NodeToRenderers = new Dictionary<int, List<SkinnedMeshRenderer>>();
            inst.InstanceCapMaterials = new List<Material>();
            inst.CapBaseColors = new List<Color>();
            inst.OutlineMeshes = new List<OutlineMeshEntry>();

            float initialOutlineScale = (Plugin.CfgOutlineScale != null) ? Plugin.CfgOutlineScale.Value : 0.85f;
            bool outlinesEnabled = (Plugin.CfgEnableOutlines == null) || Plugin.CfgEnableOutlines.Value;

            Transform hipsBone = null;
            inst.HumanoidBones.TryGetValue("hips", out hipsBone);

            for (int i = 0; i < asset.Nodes.Length; i++)
            {
                NodeBlueprint nb = asset.Nodes[i];
                if (nb.MeshIndex < 0 || nb.MeshIndex >= asset.Meshes.Length) continue;

                MeshBlueprint mb = asset.Meshes[nb.MeshIndex];
                GameObject go = inst.NodeTransforms[i].gameObject;

                Material[] subMats = new Material[mb.PrimitiveMaterialIndices.Length];
                for (int s = 0; s < subMats.Length; s++)
                {
                    int matIdx = mb.PrimitiveMaterialIndices[s];
                    if (matIdx >= 0 && matIdx < inst.InstanceMaterials.Length)
                        subMats[s] = inst.InstanceMaterials[matIdx];
                }

                bool hasSkin = (nb.SkinIndex >= 0 && nb.SkinIndex < asset.Skins.Length);
                SkinBlueprint skin = hasSkin ? asset.Skins[nb.SkinIndex] : null;
                Transform[] boneTransforms = null;
                if (hasSkin)
                {
                    boneTransforms = new Transform[skin.JointNodes.Length];
                    for (int j = 0; j < skin.JointNodes.Length; j++)
                    {
                        boneTransforms[j] = inst.NodeTransforms[skin.JointNodes[j]];
                    }
                }

                bool isHeadMesh = hasSkin
                    ? ClassifyIsHeadMesh(mb.UnityMesh, skin, headNodeSet, nb.Name)
                    : (headNodeSet.Contains(i) || IsHeadName(nb.Name));

                // For skinned non-head body meshes, split triangles cleanly into Torso vs Limbs + watertight solid-color Caps
                Mesh torsoMesh = null;
                Mesh limbsMesh = null;
                Mesh capsMesh = null;
                Color[] capLoopColors = null;
                if (!isHeadMesh && hasSkin && limbCuts.Length > 0 &&
                    TrySplitTorsoAndLimbsMesh(mb.UnityMesh, asset, mb.PrimitiveMaterialIndices, skin, limbCuts, out torsoMesh, out limbsMesh, out capsMesh, out capLoopColors))
                {
                    torsoMesh.bindposes = skin.BindPoses;
                    limbsMesh.bindposes = skin.BindPoses;

                    SkinnedMeshRenderer torsoSmr = go.AddComponent<SkinnedMeshRenderer>();
                    torsoSmr.sharedMesh = torsoMesh;
                    torsoSmr.updateWhenOffscreen = true;
                    torsoSmr.quality = SkinQuality.Bone4;
                    torsoSmr.shadowCastingMode = ShadowCastingMode.On;
                    torsoSmr.receiveShadows = true;
                    torsoSmr.sharedMaterials = subMats;
                    torsoSmr.bones = boneTransforms;
                    torsoSmr.rootBone = hipsBone != null ? hipsBone : boneTransforms[0];

                    GameObject limbsGo = new GameObject(go.name + "_Limbs");
                    limbsGo.transform.SetParent(go.transform, false);
                    limbsGo.transform.localPosition = Vector3.zero;
                    limbsGo.transform.localRotation = Quaternion.identity;
                    limbsGo.transform.localScale = Vector3.one;

                    SkinnedMeshRenderer limbsSmr = limbsGo.AddComponent<SkinnedMeshRenderer>();
                    limbsSmr.sharedMesh = limbsMesh;
                    limbsSmr.updateWhenOffscreen = true;
                    limbsSmr.quality = SkinQuality.Bone4;
                    limbsSmr.shadowCastingMode = ShadowCastingMode.On;
                    limbsSmr.receiveShadows = true;
                    limbsSmr.sharedMaterials = subMats;
                    limbsSmr.bones = boneTransforms;
                    limbsSmr.rootBone = hipsBone != null ? hipsBone : boneTransforms[0];

                    inst.AllRenderers.Add(torsoSmr);
                    inst.AllRenderers.Add(limbsSmr);
                    inst.TorsoRenderers.Add(torsoSmr);
                    inst.LimbRenderers.Add(limbsSmr);
                    inst.BodyRenderers.Add(torsoSmr);
                    inst.BodyRenderers.Add(limbsSmr);
                    RegisterNodeRenderer(inst, i, torsoSmr);
                    RegisterNodeRenderer(inst, i, limbsSmr);

                    // Build MToon inverted-hull outlines for Torso and Limbs separately
                    SkinnedMeshRenderer torsoOutline = TryCreateOutlineRenderer(
                        inst, asset, go.transform, go.name + "_TorsoOutline", torsoMesh,
                        mb.PrimitiveMaterialIndices, skin, boneTransforms, hipsBone, initialOutlineScale, outlinesEnabled);
                    if (torsoOutline != null)
                    {
                        inst.TorsoOutlineRenderers.Add(torsoOutline);
                        RegisterNodeRenderer(inst, i, torsoOutline);
                    }

                    SkinnedMeshRenderer limbsOutline = TryCreateOutlineRenderer(
                        inst, asset, go.transform, go.name + "_LimbsOutline", limbsMesh,
                        mb.PrimitiveMaterialIndices, skin, boneTransforms, hipsBone, initialOutlineScale, outlinesEnabled);
                    if (limbsOutline != null)
                    {
                        inst.LimbOutlineRenderers.Add(limbsOutline);
                        RegisterNodeRenderer(inst, i, limbsOutline);
                    }

                    if (capsMesh != null && capLoopColors != null && capLoopColors.Length > 0)
                    {
                        capsMesh.bindposes = skin.BindPoses;
                        GameObject capsGo = new GameObject(go.name + "_LimbCaps");
                        capsGo.transform.SetParent(go.transform, false);
                        capsGo.transform.localPosition = Vector3.zero;
                        capsGo.transform.localRotation = Quaternion.identity;
                        capsGo.transform.localScale = Vector3.one;

                        Shader capShader = FindBestUrpUnlitShader();
                        if (capShader == null) capShader = FindBestUrpLitShader();
                        Material[] capMats = new Material[capLoopColors.Length];
                        float initBright = Plugin.CfgModelBrightness != null ? Plugin.CfgModelBrightness.Value : 0.5f;
                        for (int cm = 0; cm < capLoopColors.Length; cm++)
                        {
                            Material cMat = new Material(capShader);
                            cMat.name = go.name + "_LimbCapMat_" + cm;
                            Color bc = capLoopColors[cm];
                            Color sc = new Color(bc.r * initBright, bc.g * initBright, bc.b * initBright, 1f);
                            if (cMat.HasProperty("_BaseColor")) cMat.SetColor("_BaseColor", sc);
                            if (cMat.HasProperty("_Color")) cMat.SetColor("_Color", sc);
                            if (cMat.HasProperty("_Cull")) cMat.SetFloat("_Cull", (float)CullMode.Off);
                            capMats[cm] = cMat;
                            inst.InstanceCapMaterials.Add(cMat);
                            inst.CapBaseColors.Add(bc);
                        }

                        SkinnedMeshRenderer capsSmr = capsGo.AddComponent<SkinnedMeshRenderer>();
                        capsSmr.sharedMesh = capsMesh;
                        capsSmr.updateWhenOffscreen = true;
                        capsSmr.quality = SkinQuality.Bone4;
                        capsSmr.shadowCastingMode = ShadowCastingMode.Off;
                        capsSmr.receiveShadows = false;
                        capsSmr.sharedMaterials = capMats;
                        capsSmr.bones = boneTransforms;
                        capsSmr.rootBone = hipsBone != null ? hipsBone : boneTransforms[0];
                        capsSmr.enabled = false; // Enabled only during first-person camera when torso is hidden

                        inst.AllRenderers.Add(capsSmr);
                        inst.LimbCapRenderers.Add(capsSmr);
                    }
                    continue;
                }

                Mesh meshCopy = UnityEngine.Object.Instantiate(mb.UnityMesh);
                meshCopy.name = mb.Name;

                SkinnedMeshRenderer smr = go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh = meshCopy;
                smr.updateWhenOffscreen = true;
                smr.quality = SkinQuality.Bone4;
                smr.shadowCastingMode = ShadowCastingMode.On;
                smr.receiveShadows = true;
                smr.sharedMaterials = subMats;

                if (hasSkin)
                {
                    meshCopy.bindposes = skin.BindPoses;
                    smr.bones = boneTransforms;
                    smr.rootBone = hipsBone != null ? hipsBone : boneTransforms[0];
                }

                inst.AllRenderers.Add(smr);
                RegisterNodeRenderer(inst, i, smr);
                if (isHeadMesh)
                {
                    inst.HeadRenderers.Add(smr);
                }
                else
                {
                    inst.BodyRenderers.Add(smr);
                    inst.TorsoRenderers.Add(smr);
                }

                // Build MToon inverted-hull outline (for head, hair, hat, etc.)
                SkinnedMeshRenderer outlineSmr = TryCreateOutlineRenderer(
                    inst, asset, go.transform, go.name + "_Outline", meshCopy,
                    mb.PrimitiveMaterialIndices, skin, boneTransforms, hipsBone, initialOutlineScale, outlinesEnabled);
                if (outlineSmr != null)
                {
                    RegisterNodeRenderer(inst, i, outlineSmr);
                    if (isHeadMesh) inst.HeadOutlineRenderers.Add(outlineSmr);
                    else inst.TorsoOutlineRenderers.Add(outlineSmr);
                }
            }

            return inst;
        }

        private static void RegisterNodeRenderer(VrmInstance inst, int nodeIndex, SkinnedMeshRenderer smr)
        {
            if (smr == null) return;
            List<SkinnedMeshRenderer> list;
            if (!inst.NodeToRenderers.TryGetValue(nodeIndex, out list))
            {
                list = new List<SkinnedMeshRenderer>();
                inst.NodeToRenderers[nodeIndex] = list;
            }
            list.Add(smr);
        }

        private static Material CreateOutlineMaterial(Shader shader, MaterialBlueprint bp)
        {
            Material mat = new Material(shader);
            mat.name = bp.Name + "_Outline";
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", bp.OutlineColor);
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", bp.OutlineColor);
            if (mat.HasProperty("_Cull")) mat.SetFloat("_Cull", (float)CullMode.Back);

            if (bp.IsTransparent)
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 1f);
                if (mat.HasProperty("_Blend")) mat.SetFloat("_Blend", 0f);
                if (mat.HasProperty("_SrcBlend")) mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
                if (mat.HasProperty("_DstBlend")) mat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", bp.TransparentWithZWrite ? 1f : 0f);
                mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Transparent");
                mat.renderQueue = (int)RenderQueue.Transparent + bp.RenderQueueOffset;
            }
            else
            {
                if (mat.HasProperty("_Surface")) mat.SetFloat("_Surface", 0f);
                if (mat.HasProperty("_ZWrite")) mat.SetFloat("_ZWrite", 1f);
                mat.DisableKeyword("_SURFACE_TYPE_TRANSPARENT");
                mat.SetOverrideTag("RenderType", "Opaque");
                mat.renderQueue = (int)RenderQueue.Geometry + bp.RenderQueueOffset;
            }
            return mat;
        }

        public static void UpdateOutlineThickness(VrmInstance inst, float thicknessScale)
        {
            if (inst == null || inst.OutlineMeshes == null) return;
            float s = Mathf.Clamp(thicknessScale, 0f, 3.0f);
            for (int i = 0; i < inst.OutlineMeshes.Count; i++)
            {
                OutlineMeshEntry e = inst.OutlineMeshes[i];
                if (e == null || e.Mesh == null || e.BaseVerts == null) continue;
                int count = e.BaseVerts.Length;
                Vector3[] displaced = new Vector3[count];
                for (int v = 0; v < count; v++)
                {
                    displaced[v] = e.BaseVerts[v] + e.SmoothNormals[v] * (e.BaseWidths[v] * s);
                }
                e.Mesh.vertices = displaced;
                e.Mesh.RecalculateBounds();
            }
        }

        private static SkinnedMeshRenderer TryCreateOutlineRenderer(
            VrmInstance inst,
            VrmModelAsset asset,
            Transform parent,
            string goName,
            Mesh srcMesh,
            int[] subMatIndices,
            SkinBlueprint skin,
            Transform[] boneTransforms,
            Transform hipsBone,
            float outlineScale,
            bool initiallyEnabled)
        {
            if (srcMesh == null || subMatIndices == null || subMatIndices.Length == 0) return null;

            List<int> activeSubmeshes = new List<int>();
            List<Material> outlineMats = new List<Material>();
            for (int s = 0; s < subMatIndices.Length && s < srcMesh.subMeshCount; s++)
            {
                int mi = subMatIndices[s];
                if (mi >= 0 && mi < asset.Materials.Length && asset.Materials[mi].HasOutline && inst.InstanceOutlineMaterials[mi] != null)
                {
                    int[] tris = srcMesh.GetTriangles(s);
                    if (tris != null && tris.Length >= 3)
                    {
                        activeSubmeshes.Add(s);
                        outlineMats.Add(inst.InstanceOutlineMaterials[mi]);
                    }
                }
            }

            if (activeSubmeshes.Count == 0) return null;

            Vector3[] srcVerts = srcMesh.vertices;
            Vector3[] srcNormals = srcMesh.normals;
            Vector2[] srcUvs = srcMesh.uv;
            BoneWeight[] srcWeights = srcMesh.boneWeights;
            int vCount = srcVerts.Length;

            // Compute smooth welded normals across UV/hard-edge seams so inverted hull never cracks!
            Dictionary<long, Vector3> weldedNormalSum = new Dictionary<long, Vector3>(vCount);
            long[] vertKeys = new long[vCount];
            for (int v = 0; v < vCount; v++)
            {
                long hx = (long)Mathf.RoundToInt(srcVerts[v].x * 2000f) + 100000L;
                long hy = (long)Mathf.RoundToInt(srcVerts[v].y * 2000f) + 100000L;
                long hz = (long)Mathf.RoundToInt(srcVerts[v].z * 2000f) + 100000L;
                long key = (hx << 40) | (hy << 20) | hz;
                vertKeys[v] = key;

                Vector3 n = (srcNormals != null && v < srcNormals.Length) ? srcNormals[v] : Vector3.up;
                Vector3 acc;
                weldedNormalSum.TryGetValue(key, out acc);
                weldedNormalSum[key] = acc + n;
            }

            Vector3[] smoothNormals = new Vector3[vCount];
            for (int v = 0; v < vCount; v++)
            {
                Vector3 sn = weldedNormalSum[vertKeys[v]];
                smoothNormals[v] = sn.sqrMagnitude > 1e-8f ? sn.normalized : Vector3.up;
            }

            // Compute per-vertex base outline width using MToon outlineWidthFactor * outlineWidthMultiplyTexture.g
            float[] baseWidths = new float[vCount];
            bool hasUvs = (srcUvs != null && srcUvs.Length == vCount);

            for (int idx = 0; idx < activeSubmeshes.Count; idx++)
            {
                int s = activeSubmeshes[idx];
                int mi = subMatIndices[s];
                MaterialBlueprint mbp = asset.Materials[mi];
                float baseW = mbp.OutlineWidth;
                Texture2D maskTex = mbp.OutlineWidthMask;
                int[] tris = srcMesh.GetTriangles(s);

                for (int t = 0; t < tris.Length; t++)
                {
                    int vi = tris[t];
                    float maskVal = 1f;
                    if (maskTex != null && hasUvs)
                    {
                        Vector2 uv = srcUvs[vi];
                        maskVal = maskTex.GetPixelBilinear(uv.x, uv.y).g;
                    }
                    float w = baseW * maskVal;
                    if (w > baseWidths[vi]) baseWidths[vi] = w;
                }
            }

            // Build extruded inverted-hull mesh with flipped triangle winding (renders ONLY silhouette back-faces!)
            Vector3[] extrudedVerts = new Vector3[vCount];
            float clampedScale = Mathf.Clamp(outlineScale, 0f, 3.0f);
            for (int v = 0; v < vCount; v++)
            {
                extrudedVerts[v] = srcVerts[v] + smoothNormals[v] * (baseWidths[v] * clampedScale);
            }

            Mesh outlineMesh = new Mesh();
            outlineMesh.name = goName;
            if (vCount > 65535) outlineMesh.indexFormat = IndexFormat.UInt32;
            outlineMesh.vertices = extrudedVerts;
            outlineMesh.normals = smoothNormals;
            if (hasUvs) outlineMesh.uv = srcUvs;
            if (srcWeights != null && srcWeights.Length == vCount) outlineMesh.boneWeights = srcWeights;
            if (skin != null) outlineMesh.bindposes = skin.BindPoses;

            outlineMesh.subMeshCount = activeSubmeshes.Count;
            int totalOutlineTris = 0;
            for (int idx = 0; idx < activeSubmeshes.Count; idx++)
            {
                int[] srcTris = srcMesh.GetTriangles(activeSubmeshes[idx]);
                List<int> flipped = new List<int>(srcTris.Length);
                for (int t = 0; t + 2 < srcTris.Length; t += 3)
                {
                    int i0 = srcTris[t];
                    int i1 = srcTris[t + 1];
                    int i2 = srcTris[t + 2];
                    // Skip masked-out zero-width triangles so they never sit coplanar and Z-fight!
                    if (baseWidths[i0] < 0.0005f && baseWidths[i1] < 0.0005f && baseWidths[i2] < 0.0005f)
                    {
                        continue;
                    }
                    flipped.Add(i0);
                    flipped.Add(i2);
                    flipped.Add(i1);
                }
                outlineMesh.SetTriangles(flipped.ToArray(), idx, false);
                totalOutlineTris += flipped.Count / 3;
            }

            if (totalOutlineTris == 0)
            {
                UnityEngine.Object.Destroy(outlineMesh);
                return null;
            }

            // Copy all blendshapes so expressions (like 菲八 shrinking the hat!) also morph the outline cleanly
            int bsCount = srcMesh.blendShapeCount;
            if (bsCount > 0)
            {
                Vector3[] dPos = new Vector3[vCount];
                Vector3[] dNorm = new Vector3[vCount];
                Vector3[] dTan = new Vector3[vCount];
                for (int b = 0; b < bsCount; b++)
                {
                    string bsName = srcMesh.GetBlendShapeName(b);
                    int frameCount = srcMesh.GetBlendShapeFrameCount(b);
                    for (int f = 0; f < frameCount; f++)
                    {
                        float fw = srcMesh.GetBlendShapeFrameWeight(b, f);
                        srcMesh.GetBlendShapeFrameVertices(b, f, dPos, dNorm, dTan);
                        outlineMesh.AddBlendShapeFrame(bsName, fw, dPos, null, null);
                    }
                }
            }

            outlineMesh.RecalculateBounds();

            OutlineMeshEntry entry = new OutlineMeshEntry();
            entry.Mesh = outlineMesh;
            entry.BaseVerts = srcVerts;
            entry.SmoothNormals = smoothNormals;
            entry.BaseWidths = baseWidths;
            inst.OutlineMeshes.Add(entry);

            GameObject outlineGo = new GameObject(goName);
            outlineGo.transform.SetParent(parent, false);
            outlineGo.transform.localPosition = Vector3.zero;
            outlineGo.transform.localRotation = Quaternion.identity;
            outlineGo.transform.localScale = Vector3.one;

            SkinnedMeshRenderer oSmr = outlineGo.AddComponent<SkinnedMeshRenderer>();
            oSmr.sharedMesh = outlineMesh;
            oSmr.updateWhenOffscreen = true;
            oSmr.quality = SkinQuality.Bone4;
            oSmr.shadowCastingMode = ShadowCastingMode.Off;
            oSmr.receiveShadows = false;
            oSmr.sharedMaterials = outlineMats.ToArray();
            if (skin != null && boneTransforms != null)
            {
                oSmr.bones = boneTransforms;
                oSmr.rootBone = hipsBone != null ? hipsBone : boneTransforms[0];
            }
            oSmr.enabled = initiallyEnabled;

            inst.AllRenderers.Add(oSmr);
            return oSmr;
        }

        private class LimbCutSpec
        {
            public HashSet<int> WeightNodes;
            public Vector3 PlaneOrigin;
            public Vector3 PlaneAxis; // Points outward along the limb toward hand/foot
            public float PlaneMargin;
        }

        private static HashSet<int> BuildLimbSubtree(VrmModelAsset asset, string primaryBone, string parentBone)
        {
            HashSet<int> set = new HashSet<int>();
            int idx;
            if (asset.HumanoidBoneNodes.TryGetValue(primaryBone, out idx))
            {
                CollectSubtree(asset, idx, set);
            }
            // Include immediate parent bone for weight continuity right at the elbow/knee cut plane
            if (!string.IsNullOrEmpty(parentBone) && asset.HumanoidBoneNodes.TryGetValue(parentBone, out idx))
            {
                set.Add(idx);
            }
            return set;
        }

        private static LimbCutSpec[] BuildLimbCutSpecs(
            VrmInstance inst,
            HashSet<int> leftArmNodes,
            HashSet<int> rightArmNodes,
            HashSet<int> leftLegNodes,
            HashSet<int> rightLegNodes)
        {
            List<LimbCutSpec> specs = new List<LimbCutSpec>();
            AddLimbCutSpec(specs, inst, leftArmNodes, "leftLowerArm", "leftHand", -0.008f);
            AddLimbCutSpec(specs, inst, rightArmNodes, "rightLowerArm", "rightHand", -0.008f);
            AddLimbCutSpec(specs, inst, leftLegNodes, "leftLowerLeg", "leftFoot", -0.004f);
            AddLimbCutSpec(specs, inst, rightLegNodes, "rightLowerLeg", "rightFoot", -0.004f);
            return specs.ToArray();
        }

        private static void AddLimbCutSpec(
            List<LimbCutSpec> specs,
            VrmInstance inst,
            HashSet<int> nodes,
            string originBone,
            string childBone,
            float margin)
        {
            if (nodes == null || nodes.Count == 0) return;
            Vector3 pOrigin, pChild;
            if (!inst.RestWorldPositions.TryGetValue(originBone, out pOrigin)) return;
            if (!inst.RestWorldPositions.TryGetValue(childBone, out pChild)) return;
            Vector3 axis = pChild - pOrigin;
            if (axis.sqrMagnitude < 1e-6f) return;

            LimbCutSpec spec = new LimbCutSpec();
            spec.WeightNodes = nodes;
            spec.PlaneOrigin = pOrigin;
            spec.PlaneAxis = axis.normalized;
            spec.PlaneMargin = margin;
            specs.Add(spec);
        }

        private static bool TrySplitTorsoAndLimbsMesh(
            Mesh src,
            VrmModelAsset asset,
            int[] subMatIndices,
            SkinBlueprint skin,
            LimbCutSpec[] limbCuts,
            out Mesh torsoMesh,
            out Mesh limbsMesh,
            out Mesh capsMesh,
            out Color[] capLoopColors)
        {
            torsoMesh = null;
            limbsMesh = null;
            capsMesh = null;
            capLoopColors = null;
            if (src == null || skin == null || limbCuts == null || limbCuts.Length == 0) return false;

            Vector3[] verts = src.vertices;
            Vector3[] normals = src.normals;
            Vector2[] uvs = src.uv;
            BoneWeight[] weights = src.boneWeights;
            if (verts == null || weights == null || weights.Length != verts.Length) return false;

            int cutCount = limbCuts.Length;
            int jointCount = skin.JointNodes.Length;
            bool[][] isJointInLimb = new bool[cutCount][];
            for (int c = 0; c < cutCount; c++)
            {
                isJointInLimb[c] = new bool[jointCount];
                for (int j = 0; j < jointCount; j++)
                {
                    isJointInLimb[c][j] = limbCuts[c].WeightNodes.Contains(skin.JointNodes[j]);
                }
            }

            // Precompute per-vertex weight for each limb
            float[][] vertLimbWeights = new float[cutCount][];
            for (int c = 0; c < cutCount; c++)
            {
                float[] arr = new float[verts.Length];
                bool[] jMask = isJointInLimb[c];
                for (int v = 0; v < verts.Length; v++)
                {
                    BoneWeight bw = weights[v];
                    float lw = 0f;
                    if (bw.boneIndex0 >= 0 && bw.boneIndex0 < jointCount && jMask[bw.boneIndex0]) lw += bw.weight0;
                    if (bw.boneIndex1 >= 0 && bw.boneIndex1 < jointCount && jMask[bw.boneIndex1]) lw += bw.weight1;
                    if (bw.boneIndex2 >= 0 && bw.boneIndex2 < jointCount && jMask[bw.boneIndex2]) lw += bw.weight2;
                    if (bw.boneIndex3 >= 0 && bw.boneIndex3 < jointCount && jMask[bw.boneIndex3]) lw += bw.weight3;
                    arr[v] = lw;
                }
                vertLimbWeights[c] = arr;
            }

            // Assign welded position IDs (to match boundary edges across UV seams)
            int[] vertToPosId = new int[verts.Length];
            Dictionary<long, int> posHashToId = new Dictionary<long, int>(verts.Length);
            int nextPosId = 0;
            for (int v = 0; v < verts.Length; v++)
            {
                long hx = (long)Mathf.RoundToInt(verts[v].x * 2000f) + 100000L;
                long hy = (long)Mathf.RoundToInt(verts[v].y * 2000f) + 100000L;
                long hz = (long)Mathf.RoundToInt(verts[v].z * 2000f) + 100000L;
                long key = (hx << 40) | (hy << 20) | hz;
                int pid;
                if (!posHashToId.TryGetValue(key, out pid))
                {
                    pid = nextPosId++;
                    posHashToId[key] = pid;
                }
                vertToPosId[v] = pid;
            }

            int subCount = src.subMeshCount;
            List<int[]> torsoSubs = new List<int[]>(subCount);
            List<int[]> limbSubs = new List<int[]>(subCount);
            int totalTorsoTris = 0;
            int totalLimbTris = 0;

            HashSet<long> torsoUndirectedEdges = new HashSet<long>();
            // Store (submesh, vA, vB, limbIdx) for limb triangles to detect exact Torso-Limb cut edges
            List<int> limbTriSub = new List<int>();
            List<int> limbTriV0 = new List<int>();
            List<int> limbTriV1 = new List<int>();
            List<int> limbTriV2 = new List<int>();
            List<int> limbTriOwner = new List<int>();

            for (int s = 0; s < subCount; s++)
            {
                int[] tris = src.GetTriangles(s);
                List<int> tList = new List<int>(tris.Length);
                List<int> lList = new List<int>(tris.Length);

                for (int t = 0; t + 2 < tris.Length; t += 3)
                {
                    int i0 = tris[t];
                    int i1 = tris[t + 1];
                    int i2 = tris[t + 2];
                    Vector3 centroid = (verts[i0] + verts[i1] + verts[i2]) * (1f / 3f);

                    int matchedLimb = -1;
                    for (int c = 0; c < cutCount; c++)
                    {
                        float avgW = (vertLimbWeights[c][i0] + vertLimbWeights[c][i1] + vertLimbWeights[c][i2]) * (1f / 3f);
                        if (avgW < 0.25f) continue;

                        float proj = Vector3.Dot(centroid - limbCuts[c].PlaneOrigin, limbCuts[c].PlaneAxis);
                        if (proj >= limbCuts[c].PlaneMargin)
                        {
                            matchedLimb = c;
                            break;
                        }
                    }

                    if (matchedLimb >= 0)
                    {
                        lList.Add(i0);
                        lList.Add(i1);
                        lList.Add(i2);
                        limbTriSub.Add(s);
                        limbTriV0.Add(i0);
                        limbTriV1.Add(i1);
                        limbTriV2.Add(i2);
                        limbTriOwner.Add(matchedLimb);
                    }
                    else
                    {
                        tList.Add(i0);
                        tList.Add(i1);
                        tList.Add(i2);
                        torsoUndirectedEdges.Add(PackUndirectedEdge(vertToPosId[i0], vertToPosId[i1]));
                        torsoUndirectedEdges.Add(PackUndirectedEdge(vertToPosId[i1], vertToPosId[i2]));
                        torsoUndirectedEdges.Add(PackUndirectedEdge(vertToPosId[i2], vertToPosId[i0]));
                    }
                }

                torsoSubs.Add(tList.ToArray());
                limbSubs.Add(lList.ToArray());
                totalTorsoTris += tList.Count / 3;
                totalLimbTris += lList.Count / 3;
            }

            if (totalTorsoTris == 0 || totalLimbTris == 0)
            {
                return false;
            }

            torsoMesh = UnityEngine.Object.Instantiate(src);
            torsoMesh.name = src.name + "_Torso";
            torsoMesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++) torsoMesh.SetTriangles(torsoSubs[s], s, false);
            torsoMesh.RecalculateBounds();

            limbsMesh = UnityEngine.Object.Instantiate(src);
            limbsMesh.name = src.name + "_Limbs";
            limbsMesh.subMeshCount = subCount;
            for (int s = 0; s < subCount; s++) limbsMesh.SetTriangles(limbSubs[s], s, false);
            limbsMesh.RecalculateBounds();

            // Build solid-color watertight cap mesh across exact Torso-Limb cut edges (one clean solid cap per limb!)
            capsMesh = BuildLimbCapsMesh(
                src.name + "_LimbCaps",
                asset,
                subMatIndices,
                verts,
                uvs,
                weights,
                vertToPosId,
                limbCuts,
                torsoUndirectedEdges,
                limbTriSub,
                limbTriV0,
                limbTriV1,
                limbTriV2,
                limbTriOwner,
                out capLoopColors);

            Plugin.Log.LogInfo(string.Format(
                "[VrmLoader] Split '{0}' into Torso ({1} tris) + Limbs ({2} tris) + Caps ({3} tris).",
                src.name, totalTorsoTris, totalLimbTris, capsMesh != null ? (capsMesh.triangles.Length / 3) : 0));
            return true;
        }

        private static long PackUndirectedEdge(int a, int b)
        {
            int lo = a < b ? a : b;
            int hi = a < b ? b : a;
            return ((long)lo << 32) | (uint)hi;
        }

        private static Mesh BuildLimbCapsMesh(
            string capName,
            VrmModelAsset asset,
            int[] subMatIndices,
            Vector3[] srcVerts,
            Vector2[] srcUvs,
            BoneWeight[] srcWeights,
            int[] vertToPosId,
            LimbCutSpec[] limbCuts,
            HashSet<long> torsoUndirectedEdges,
            List<int> limbTriSub,
            List<int> limbTriV0,
            List<int> limbTriV1,
            List<int> limbTriV2,
            List<int> limbTriOwner,
            out Color[] capLoopColors)
        {
            capLoopColors = null;
            int cutCount = limbCuts.Length;
            List<int>[] edgeVA = new List<int>[cutCount];
            List<int>[] edgeVB = new List<int>[cutCount];
            List<int>[] edgeSub = new List<int>[cutCount];
            for (int c = 0; c < cutCount; c++)
            {
                edgeVA[c] = new List<int>();
                edgeVB[c] = new List<int>();
                edgeSub[c] = new List<int>();
            }

            // Collect directed edges of limb triangles that border the torso mesh
            for (int t = 0; t < limbTriV0.Count; t++)
            {
                int c = limbTriOwner[t];
                int s = limbTriSub[t];
                int i0 = limbTriV0[t];
                int i1 = limbTriV1[t];
                int i2 = limbTriV2[t];

                if (torsoUndirectedEdges.Contains(PackUndirectedEdge(vertToPosId[i0], vertToPosId[i1])))
                {
                    edgeVA[c].Add(i0); edgeVB[c].Add(i1); edgeSub[c].Add(s);
                }
                if (torsoUndirectedEdges.Contains(PackUndirectedEdge(vertToPosId[i1], vertToPosId[i2])))
                {
                    edgeVA[c].Add(i1); edgeVB[c].Add(i2); edgeSub[c].Add(s);
                }
                if (torsoUndirectedEdges.Contains(PackUndirectedEdge(vertToPosId[i2], vertToPosId[i0])))
                {
                    edgeVA[c].Add(i2); edgeVB[c].Add(i0); edgeSub[c].Add(s);
                }
            }

            List<Vector3> capVerts = new List<Vector3>();
            List<Vector3> capNormals = new List<Vector3>();
            List<BoneWeight> capWeights = new List<BoneWeight>();
            List<int[]> capSubTrisList = new List<int[]>();
            List<Color> loopColors = new List<Color>();

            bool hasUvs = (srcUvs != null && srcUvs.Length == srcVerts.Length);

            for (int c = 0; c < cutCount; c++)
            {
                int eCount = edgeVA[c].Count;
                if (eCount < 3) continue;

                Vector3 center = Vector3.zero;
                Color colorSum = Color.black;
                int colorSamples = 0;

                for (int e = 0; e < eCount; e++)
                {
                    int va = edgeVA[c][e];
                    int vb = edgeVB[c][e];
                    center += srcVerts[va] + srcVerts[vb];

                    if (hasUvs && asset != null && subMatIndices != null)
                    {
                        int sIdx = edgeSub[c][e];
                        if (sIdx >= 0 && sIdx < subMatIndices.Length)
                        {
                            int mi = subMatIndices[sIdx];
                            if (mi >= 0 && mi < asset.Materials.Length && asset.Materials[mi].SharedMaterial != null)
                            {
                                Material sm = asset.Materials[mi].SharedMaterial;
                                Texture2D tex = sm.HasProperty("_BaseMap") ? (sm.GetTexture("_BaseMap") as Texture2D) : null;
                                if (tex != null)
                                {
                                    Color ca = tex.GetPixelBilinear(srcUvs[va].x, srcUvs[va].y);
                                    Color cb = tex.GetPixelBilinear(srcUvs[vb].x, srcUvs[vb].y);
                                    // Prefer non-black pixels from the fabric so dark seams don't muddy the solid cap
                                    if (ca.r + ca.g + ca.b > 0.45f) { colorSum += ca; colorSamples++; }
                                    if (cb.r + cb.g + cb.b > 0.45f) { colorSum += cb; colorSamples++; }
                                }
                            }
                        }
                    }
                }
                center /= (eCount * 2f);

                // Clean solid color matching the sleeve/sock fabric (no stretched UV starburst!)
                Color capColor = colorSamples > 0
                    ? new Color(colorSum.r / colorSamples, colorSum.g / colorSamples, colorSum.b / colorSamples, 1f)
                    : new Color(0.92f, 0.90f, 0.88f, 1f);
                // Slightly darken interior cap (0.85x) so it looks like a natural recessed cuff/sock top
                capColor = new Color(capColor.r * 0.88f, capColor.g * 0.88f, capColor.b * 0.88f, 1f);
                loopColors.Add(capColor);

                Vector3 capNormal = -limbCuts[c].PlaneAxis;
                BoneWeight centerWeight = srcWeights[edgeVA[c][0]];

                int centerIdx = capVerts.Count;
                capVerts.Add(center);
                capNormals.Add(capNormal);
                capWeights.Add(centerWeight);

                List<int> loopTris = new List<int>(eCount * 3);
                for (int e = 0; e < eCount; e++)
                {
                    int va = edgeVA[c][e];
                    int vb = edgeVB[c][e];

                    int idxA = capVerts.Count;
                    capVerts.Add(srcVerts[va]);
                    capNormals.Add(capNormal);
                    capWeights.Add(srcWeights[va]);

                    int idxB = capVerts.Count;
                    capVerts.Add(srcVerts[vb]);
                    capNormals.Add(capNormal);
                    capWeights.Add(srcWeights[vb]);

                    Vector3 triN = Vector3.Cross(srcVerts[vb] - center, srcVerts[va] - center);
                    if (Vector3.Dot(triN, capNormal) >= 0f)
                    {
                        loopTris.Add(centerIdx);
                        loopTris.Add(idxB);
                        loopTris.Add(idxA);
                    }
                    else
                    {
                        loopTris.Add(centerIdx);
                        loopTris.Add(idxA);
                        loopTris.Add(idxB);
                    }
                }
                capSubTrisList.Add(loopTris.ToArray());
            }

            if (capVerts.Count < 3 || capSubTrisList.Count == 0) return null;

            capLoopColors = loopColors.ToArray();
            Mesh capMesh = new Mesh();
            capMesh.name = capName;
            capMesh.SetVertices(capVerts);
            capMesh.SetNormals(capNormals);
            capMesh.boneWeights = capWeights.ToArray();
            capMesh.subMeshCount = capSubTrisList.Count;
            for (int s = 0; s < capSubTrisList.Count; s++)
            {
                capMesh.SetTriangles(capSubTrisList[s], s, false);
            }
            capMesh.RecalculateBounds();
            return capMesh;
        }

        private static void CollectSubtree(VrmModelAsset asset, int nodeIdx, HashSet<int> set)
        {
            if (nodeIdx < 0 || nodeIdx >= asset.Nodes.Length || set.Contains(nodeIdx)) return;
            set.Add(nodeIdx);
            int[] ch = asset.Nodes[nodeIdx].Children;
            for (int i = 0; i < ch.Length; i++) CollectSubtree(asset, ch[i], set);
        }

        private static bool IsHeadName(string name)
        {
            if (string.IsNullOrEmpty(name)) return false;
            string low = name.ToLowerInvariant();
            return low.Contains("head") || low.Contains("hair") || low.Contains("hat") || low.Contains("face") || low.Contains("eye");
        }

        private static bool ClassifyIsHeadMesh(Mesh mesh, SkinBlueprint skin, HashSet<int> headNodeSet, string nodeName)
        {
            if (IsHeadName(nodeName)) return true;

            BoneWeight[] weights = mesh.boneWeights;
            if (weights == null || weights.Length == 0) return false;

            float headWeightSum = 0f;
            float totalWeightSum = 0f;
            int step = Math.Max(1, weights.Length / 256);

            for (int i = 0; i < weights.Length; i += step)
            {
                BoneWeight bw = weights[i];
                AccumulateHeadWeight(bw.boneIndex0, bw.weight0, skin, headNodeSet, ref headWeightSum, ref totalWeightSum);
                AccumulateHeadWeight(bw.boneIndex1, bw.weight1, skin, headNodeSet, ref headWeightSum, ref totalWeightSum);
                AccumulateHeadWeight(bw.boneIndex2, bw.weight2, skin, headNodeSet, ref headWeightSum, ref totalWeightSum);
                AccumulateHeadWeight(bw.boneIndex3, bw.weight3, skin, headNodeSet, ref headWeightSum, ref totalWeightSum);
            }

            return totalWeightSum > 0.01f && (headWeightSum / totalWeightSum) >= 0.65f;
        }

        private static void AccumulateHeadWeight(
            int jointIdx, float weight, SkinBlueprint skin, HashSet<int> headNodeSet,
            ref float headSum, ref float totalSum)
        {
            if (weight <= 0.001f || jointIdx < 0 || jointIdx >= skin.JointNodes.Length) return;
            totalSum += weight;
            if (headNodeSet.Contains(skin.JointNodes[jointIdx])) headSum += weight;
        }
    }
}
