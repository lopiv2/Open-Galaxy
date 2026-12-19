#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Extracts standalone materials (.mat) and textures (.png/.jpg) from an
// imported GLB (glTFast) so they can be reused outside the model sub-assets.
// Textures are copied from the GLB binary chunk (original bytes, lossless);
// materials are duplicated from glTFast's imported materials and re-bound to
// the extracted texture assets.
public class GlbMaterialExtractorWindow : EditorWindow
{
    public const string MenuPath = "Tools/Open Galaxy/Extract GLB Materials & Textures";

    [Serializable]
    public class Settings
    {
        public GameObject glb;
        public string materialsFolder = "";
        public string texturesFolder = "";
        public bool overwrite = true;
    }

    [Serializable]
    private class GlbTextureInfo
    {
        public int index = -1;
        public int texCoord;
        public float scale = 1f;
        public float strength = 1f;
    }

    [Serializable]
    private class GlbPbr
    {
        public GlbTextureInfo baseColorTexture;
        public GlbTextureInfo metallicRoughnessTexture;
        public float[] baseColorFactor;
        public float metallicFactor = 1f;
        public float roughnessFactor = 1f;
    }

    [Serializable]
    private class GlbMaterialDef
    {
        public string name = "";
        public GlbPbr pbrMetallicRoughness;
        public GlbTextureInfo normalTexture;
        public GlbTextureInfo occlusionTexture;
        public GlbTextureInfo emissiveTexture;
        public float[] emissiveFactor;
        public string alphaMode = "OPAQUE";
        public float alphaCutoff = 0.5f;
        public bool doubleSided;
    }

    [Serializable]
    private class GlbTextureDef
    {
        public int source = -1;
        public string name = "";
    }

    [Serializable]
    private class GlbImageDef
    {
        public string uri = "";
        public string mimeType = "";
        public int bufferView = -1;
        public string name = "";
    }

    [Serializable]
    private class GlbBufferViewDef
    {
        public int buffer;
        public int byteOffset;
        public int byteLength;
    }

    [Serializable]
    private class GlbJsonDef
    {
        public GlbMaterialDef[] materials;
        public GlbTextureDef[] textures;
        public GlbImageDef[] images;
        public GlbBufferViewDef[] bufferViews;
    }

    [SerializeField] private Settings current = new Settings();
    private string statusMessage = "Selecciona un .glb importado para extraer sus materiales y texturas.";
    private MessageType statusType = MessageType.Info;
    private Vector2 scroll;
    private GameObject lastSelectedGlb;

    [UnityEditor.MenuItem(MenuPath)]
    private static void ShowWindow()
    {
        GetWindow<GlbMaterialExtractorWindow>("GLB Extractor");
    }

    private void OnEnable()
    {
        if (current == null)
            current = new Settings();
        TryUseSelection();
    }

    private void OnSelectionChange()
    {
        TryUseSelection();
        Repaint();
    }

    private void TryUseSelection()
    {
        UnityEngine.Object selected = Selection.activeObject;
        if (selected == null || EditorUtility.IsPersistent(selected) == false)
            return;

        string path = AssetDatabase.GetAssetPath(selected);
        if (string.IsNullOrEmpty(path) || path.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) == false)
            return;

        GameObject glb = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (glb != null && glb != current.glb)
            SetSource(glb);
    }

    private void SetSource(GameObject glb)
    {
        current.glb = glb;
        if (glb == null)
            return;

        string path = AssetDatabase.GetAssetPath(glb);
        string dir = Path.GetDirectoryName(path).Replace('\\', '/');
        current.materialsFolder = dir + "/Materials";
        current.texturesFolder = dir + "/Textures";
        statusMessage = "GLB seleccionado: " + path;
        statusType = MessageType.Info;
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);

        EditorGUILayout.LabelField("Open Galaxy — Extract GLB Materials & Textures", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "Extrae los materiales y texturas de un .glb importado con glTFast a assets independientes. "
            + "Las texturas se copian tal cual del bloque binario (PNG/JPG) y los .mat se recrean con el shader "
            + "de glTFast reasignados a esas texturas. Reejecutable: actualiza los assets existentes.",
            MessageType.None);

        if (EditorApplication.isPlaying)
            EditorGUILayout.HelpBox("Sal del Play Mode para extraer assets.", MessageType.Warning);

        EditorGUILayout.Space(4f);
        EditorGUI.BeginChangeCheck();
        GameObject newGlb = (GameObject)EditorGUILayout.ObjectField(
            "GLB", current.glb, typeof(GameObject), false);
        if (EditorGUI.EndChangeCheck())
            SetSource(newGlb);

        if (current.glb != null)
        {
            string glbPath = AssetDatabase.GetAssetPath(current.glb);
            bool isGlb = glbPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase);
            EditorGUILayout.LabelField("Asset:", glbPath, EditorStyles.miniLabel);
            if (isGlb == false)
                EditorGUILayout.HelpBox("El asset debe ser un archivo .glb.", MessageType.Warning);

            current.materialsFolder = EditorGUILayout.TextField("Carpeta Materials", current.materialsFolder ?? "");
            current.texturesFolder = EditorGUILayout.TextField("Carpeta Textures", current.texturesFolder ?? "");
            current.overwrite = EditorGUILayout.Toggle("Sobrescribir assets existentes", current.overwrite);
        }

        EditorGUILayout.Space(8f);
        bool canExtract = EditorApplication.isPlaying == false
            && current.glb != null
            && AssetDatabase.GetAssetPath(current.glb).EndsWith(".glb", StringComparison.OrdinalIgnoreCase);
        GUI.enabled = canExtract;

        if (GUILayout.Button("Extraer materiales y texturas", GUILayout.Height(34f)))
        {
            string message;
            bool ok = Extract(current, out message);
            statusMessage = message;
            statusType = ok ? MessageType.Info : MessageType.Error;
        }

        GUI.enabled = true;
        EditorGUILayout.Space(4f);
        EditorGUILayout.HelpBox(statusMessage, statusType);
        EditorGUILayout.EndScrollView();
    }

    public static bool Extract(Settings settings, out string status)
    {
        status = "";
        if (settings == null || settings.glb == null)
        {
            status = "Falta el GLB origen.";
            return false;
        }

        string glbPath = AssetDatabase.GetAssetPath(settings.glb);
        if (string.IsNullOrEmpty(glbPath) || glbPath.EndsWith(".glb", StringComparison.OrdinalIgnoreCase) == false)
        {
            status = "El origen debe ser un asset .glb.";
            return false;
        }

        string matFolder = NormalizeFolder(settings.materialsFolder);
        string texFolder = NormalizeFolder(settings.texturesFolder);
        if (matFolder == null || texFolder == null)
        {
            status = "Las carpetas deben estar dentro de Assets/ (p. ej. Assets/Data/.../Materials).";
            return false;
        }

        string json;
        byte[] bin;
        if (TryReadGlb(glbPath, out json, out bin) == false)
        {
            status = "No se pudo leer el contenedor GLB: " + glbPath;
            return false;
        }

        GlbJsonDef defs = null;
        try { defs = JsonUtility.FromJson<GlbJsonDef>(json); }
        catch (Exception e)
        {
            status = "JSON glTF inválido: " + e.Message;
            return false;
        }
        if (defs == null)
        {
            status = "JSON glTF vacío.";
            return false;
        }

        try
        {
            EnsureAssetFolder(matFolder);
            EnsureAssetFolder(texFolder);

            // 1) Build semantic names per image index from material slots.
            Dictionary<int, Semantic> semantics = BuildImageSemantics(defs);
            if (defs.images != null)
            {
                for (int i = 0; i < defs.images.Length; i++)
                {
                    if (semantics.ContainsKey(i) == false)
                        semantics[i] = new Semantic { stem = "image_" + i, slot = "" };
                }
            }

            // 2) Extract original image bytes.
            Dictionary<int, string> texturePaths = new Dictionary<int, string>();
            Dictionary<int, Texture2D> textures = new Dictionary<int, Texture2D>();
            int textureCount = 0;

            foreach (KeyValuePair<int, Semantic> entry in semantics)
            {
                int imageIndex = entry.Key;
                if (defs.images == null || imageIndex < 0 || imageIndex >= defs.images.Length)
                    continue;

                GlbImageDef image = defs.images[imageIndex];
                byte[] bytes = ExtractImageBytes(image, defs.bufferViews, bin);
                if (bytes == null || bytes.Length == 0)
                {
                    Debug.LogWarning("[GLB] No image data for image_" + imageIndex + " in " + glbPath);
                    continue;
                }

                string ext = ExtensionForMime(image.mimeType, image.uri);
                string texPath = texFolder + "/" + UniqueFileName(entry.Value.stem, ext, texturePaths);
                if (settings.overwrite == false && File.Exists(texPath))
                {
                    Texture2D existingTex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                    if (existingTex != null)
                    {
                        textures[imageIndex] = existingTex;
                        texturePaths[imageIndex] = texPath;
                        textureCount++;
                        continue;
                    }
                }

                File.WriteAllBytes(texPath, bytes);
                AssetDatabase.ImportAsset(texPath, ImportAssetOptions.ForceUpdate);
                ConfigureTextureImporter(texPath, entry.Value.slot);

                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
                if (tex == null)
                {
                    Debug.LogWarning("[GLB] Unity could not import texture " + texPath);
                    continue;
                }
                textures[imageIndex] = tex;
                texturePaths[imageIndex] = texPath;
                textureCount++;
            }

            // 3) Duplicate glTFast materials and bind extracted textures.
            List<Material> importedMaterials = new List<Material>();
            foreach (UnityEngine.Object obj in AssetDatabase.LoadAllAssetsAtPath(glbPath))
            {
                Material m = obj as Material;
                if (m != null)
                    importedMaterials.Add(m);
            }

            int materialCount = 0;
            if (defs.materials != null)
            {
                for (int i = 0; i < defs.materials.Length; i++)
                {
                    GlbMaterialDef def = defs.materials[i];
                    string rawName = def != null && string.IsNullOrEmpty(def.name) == false
                        ? def.name : "material_" + i;
                    string matName = SafeFileName(rawName);
                    Material source = FindImportedMaterial(importedMaterials, rawName, i);
                    if (source == null)
                    {
                        Debug.LogWarning("[GLB] Imported material not found for " + rawName);
                        continue;
                    }

                    Material copy = new Material(source);
                    copy.name = matName;
                    Dictionary<string, int> propertyImages = BuildMaterialPropertyImages(def, defs);
                    foreach (string prop in copy.GetTexturePropertyNames())
                    {
                        int imageIndex = -1;
                        if (propertyImages.TryGetValue(prop, out imageIndex) == false)
                        {
                            Texture oldTex = source.GetTexture(prop);
                            imageIndex = ImageIndexFromTextureName(oldTex != null ? oldTex.name : "");
                        }

                        Texture2D tex;
                        if (imageIndex >= 0 && textures.TryGetValue(imageIndex, out tex))
                            copy.SetTexture(prop, tex);
                    }

                    string matPath = matFolder + "/" + matName + ".mat";
                    Material existing = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (existing != null)
                    {
                        if (settings.overwrite == false)
                        {
                            DestroyImmediate(copy);
                            materialCount++;
                            continue;
                        }
                        EditorUtility.CopySerialized(copy, existing);
                        EditorUtility.SetDirty(existing);
                        DestroyImmediate(copy);
                    }
                    else
                    {
                        AssetDatabase.CreateAsset(copy, matPath);
                    }
                    materialCount++;
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorGUIUtility.PingObject(AssetDatabase.LoadAssetAtPath<Texture2D>(
                texturePaths.Count > 0 ? FirstValue(texturePaths) : ""));
            status = "Extraídos " + materialCount + " materiales en " + matFolder
                + " y " + textureCount + " texturas en " + texFolder + ".";
            return true;
        }
        catch (Exception e)
        {
            status = "Error extrayendo GLB: " + e.Message;
            return false;
        }
    }

    private class Semantic
    {
        public string stem;
        public string slot;
    }

    private static Dictionary<int, Semantic> BuildImageSemantics(GlbJsonDef defs)
    {
        Dictionary<int, Semantic> result = new Dictionary<int, Semantic>();
        if (defs == null || defs.materials == null || defs.textures == null)
            return result;

        for (int i = 0; i < defs.materials.Length; i++)
        {
            GlbMaterialDef mat = defs.materials[i];
            if (mat == null)
                continue;
            string matName = SafeFileName(string.IsNullOrEmpty(mat.name) ? "material_" + i : mat.name);
            if (mat.pbrMetallicRoughness != null)
            {
                AddSemantic(result, defs, mat.pbrMetallicRoughness.baseColorTexture, matName, "baseColor");
                AddSemantic(result, defs, mat.pbrMetallicRoughness.metallicRoughnessTexture, matName, "metallicRoughness");
            }
            AddSemantic(result, defs, mat.normalTexture, matName, "normal");
            AddSemantic(result, defs, mat.occlusionTexture, matName, "occlusion");
            AddSemantic(result, defs, mat.emissiveTexture, matName, "emissive");
        }
        return result;
    }

    private static void AddSemantic(Dictionary<int, Semantic> map, GlbJsonDef defs,
        GlbTextureInfo info, string matName, string slot)
    {
        if (map == null || defs == null || defs.textures == null || info == null || info.index < 0
            || info.index >= defs.textures.Length)
            return;

        GlbTextureDef texDef = defs.textures[info.index];
        if (texDef == null || texDef.source < 0)
            return;

        if (map.ContainsKey(texDef.source))
            return;

        map[texDef.source] = new Semantic
        {
            stem = matName + "_" + slot,
            slot = slot
        };
    }

    private static Dictionary<string, int> BuildMaterialPropertyImages(GlbMaterialDef mat, GlbJsonDef defs)
    {
        Dictionary<string, int> result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (mat == null || defs == null || defs.textures == null)
            return result;

        if (mat.pbrMetallicRoughness != null)
        {
            AddPropertyImage(result, defs, "baseColorTexture", mat.pbrMetallicRoughness.baseColorTexture);
            AddPropertyImage(result, defs, "metallicRoughnessTexture", mat.pbrMetallicRoughness.metallicRoughnessTexture);
        }
        AddPropertyImage(result, defs, "normalTexture", mat.normalTexture);
        AddPropertyImage(result, defs, "occlusionTexture", mat.occlusionTexture);
        AddPropertyImage(result, defs, "emissiveTexture", mat.emissiveTexture);
        return result;
    }

    private static void AddPropertyImage(Dictionary<string, int> map, GlbJsonDef defs,
        string propertyName, GlbTextureInfo info)
    {
        if (info == null || info.index < 0 || info.index >= defs.textures.Length)
            return;
        GlbTextureDef texDef = defs.textures[info.index];
        if (texDef != null && texDef.source >= 0)
            map[propertyName] = texDef.source;
    }

    private static Material FindImportedMaterial(List<Material> imported, string rawName, int index)
    {
        foreach (Material m in imported)
        {
            if (m != null && string.Equals(m.name, rawName, StringComparison.OrdinalIgnoreCase))
                return m;
        }
        // Fallback: glTFast may suffix duplicated names; match by index if counts align.
        if (index >= 0 && index < imported.Count)
            return imported[index];
        return null;
    }

    private static byte[] ExtractImageBytes(GlbImageDef image, GlbBufferViewDef[] views, byte[] bin)
    {
        if (image == null)
            return null;

        if (string.IsNullOrEmpty(image.uri) == false)
        {
            if (image.uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            {
                int comma = image.uri.IndexOf(',');
                if (comma >= 0)
                {
                    try { return Convert.FromBase64String(image.uri.Substring(comma + 1)); }
                    catch (Exception) { return null; }
                }
            }
            return null; // external .gltf URI is outside this GLB-only extractor
        }

        if (image.bufferView >= 0 && views != null && image.bufferView < views.Length && bin != null)
        {
            GlbBufferViewDef view = views[image.bufferView];
            if (view != null && view.byteOffset >= 0 && view.byteLength > 0
                && view.byteOffset + view.byteLength <= bin.Length)
            {
                byte[] data = new byte[view.byteLength];
                Buffer.BlockCopy(bin, view.byteOffset, data, 0, view.byteLength);
                return data;
            }
        }
        return null;
    }

    private static string ExtensionForMime(string mimeType, string uri)
    {
        string mime = (mimeType ?? "").ToLowerInvariant();
        string rawUri = uri ?? "";
        if (mime.Contains("png") || rawUri.ToLowerInvariant().Contains("image/png"))
            return ".png";
        if (mime.Contains("jpeg") || mime.Contains("jpg") || rawUri.ToLowerInvariant().Contains("image/jpeg"))
            return ".jpg";
        return ".bin";
    }

    private static int ImageIndexFromTextureName(string textureName)
    {
        if (string.IsNullOrEmpty(textureName))
            return -1;

        string name = textureName.Trim();
        int underscore = name.LastIndexOf('_');
        if (underscore < 0 || underscore + 1 >= name.Length)
            return -1;

        int index;
        if (int.TryParse(name.Substring(underscore + 1), out index))
            return index;
        return -1;
    }

    private static string UniqueFileName(string stem, string extension, Dictionary<int, string> used)
    {
        // Collision handling is only for duplicate semantic stems; callers
        // usually get unique material names.
        if (used == null || used.Count == 0)
            return stem + extension;

        foreach (string path in used.Values)
        {
            if (Path.GetFileName(path).Equals(stem + extension, StringComparison.OrdinalIgnoreCase))
            {
                int n = 2;
                while (true)
                {
                    string candidate = stem + "_" + n + extension;
                    bool exists = false;
                    foreach (string p in used.Values)
                    {
                        if (Path.GetFileName(p).Equals(candidate, StringComparison.OrdinalIgnoreCase))
                        {
                            exists = true;
                            break;
                        }
                    }
                    if (exists == false)
                        return candidate;
                    n++;
                }
            }
        }
        return stem + extension;
    }

    private static void ConfigureTextureImporter(string path, string slot)
    {
        TextureImporter importer = AssetImporter.GetAtPath(path) as TextureImporter;
        if (importer == null)
            return;

        bool changed = false;
        if (string.Equals(slot, "normal", StringComparison.OrdinalIgnoreCase))
        {
            if (importer.textureType != TextureImporterType.NormalMap)
            {
                importer.textureType = TextureImporterType.NormalMap;
                changed = true;
            }
        }
        else
        {
            bool linear = string.Equals(slot, "metallicRoughness", StringComparison.OrdinalIgnoreCase)
                || string.Equals(slot, "occlusion", StringComparison.OrdinalIgnoreCase);
            if (importer.textureType != TextureImporterType.Default)
            {
                importer.textureType = TextureImporterType.Default;
                changed = true;
            }
            if (importer.sRGBTexture != (linear == false))
            {
                importer.sRGBTexture = linear == false;
                changed = true;
            }
        }

        if (changed)
            importer.SaveAndReimport();
    }

    private static bool TryReadGlb(string path, out string json, out byte[] bin)
    {
        json = null;
        bin = null;

        try
        {
            byte[] data = File.ReadAllBytes(path);
            if (data.Length < 20)
                return false;

            uint magic = BitConverter.ToUInt32(data, 0);
            uint version = BitConverter.ToUInt32(data, 4);
            if (magic != 0x46546C67u || version != 2u) // "glTF"
                return false;

            int offset = 12;
            while (offset + 8 <= data.Length)
            {
                int chunkLength = (int)BitConverter.ToUInt32(data, offset);
                uint chunkType = BitConverter.ToUInt32(data, offset + 4);
                offset += 8;
                if (chunkLength < 0 || offset + chunkLength > data.Length)
                    return false;

                if (chunkType == 0x4E4F534Au) // JSON
                {
                    json = Encoding.UTF8.GetString(data, offset, chunkLength);
                }
                else if (chunkType == 0x004E4942u) // BIN
                {
                    bin = new byte[chunkLength];
                    Buffer.BlockCopy(data, offset, bin, 0, chunkLength);
                }

                offset += chunkLength;
                if ((chunkLength & 3) != 0)
                    offset += 4 - (chunkLength & 3);
            }

            return json != null;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static string NormalizeFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
            return null;

        string normalized = folder.Trim().Replace('\\', '/').TrimEnd('/');
        if (normalized.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) == false)
            return null;
        if (normalized.Contains(".."))
            return null;
        return normalized;
    }

    private static void EnsureAssetFolder(string folder)
    {
        if (string.IsNullOrEmpty(folder))
            return;
        folder = folder.Replace('\\', '/').TrimEnd('/');
        if (AssetDatabase.IsValidFolder(folder))
            return;

        string[] parts = folder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            if (string.IsNullOrEmpty(parts[i]))
                continue;
            string next = current + "/" + parts[i];
            if (AssetDatabase.IsValidFolder(next) == false)
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }

    private static string SafeFileName(string raw)
    {
        if (string.IsNullOrEmpty(raw))
            return "asset";

        StringBuilder sb = new StringBuilder(raw.Length);
        for (int i = 0; i < raw.Length; i++)
        {
            char c = raw[i];
            if ((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')
                || c == '_' || c == '-' || c == ' ')
                sb.Append(c);
            else
                sb.Append('_');
        }

        string result = sb.ToString().Trim();
        return string.IsNullOrEmpty(result) ? "asset" : result;
    }

    private static string FirstValue(Dictionary<int, string> dict)
    {
        foreach (string value in dict.Values)
            return value;
        return "";
    }
}
#endif
