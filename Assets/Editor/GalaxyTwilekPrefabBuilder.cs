using UnityEditor;
using UnityEngine;

// Autoría de parejas cuerpo/cabeza de prueba (cuerpos SIN cabeza por profesión,
// cabezas por raza; ver CharacterHeadSlot):
//   twilek_explorer.fbx   + twilek_male_head_01.fbx   (carpeta bodies/ + twilek/)
//   explorer_body_male_02 + zabrak_male_head_01.fbx   (cuerpo/cabeza Zabrak)
// Salidas en Resources (único sitio cargable por Resources.Load):
//   objects/characters/twilek_explorer.prefab        objects/characters/zabrak_explorer.prefab
//   objects/characters/heads/twilek_male_head_01.prefab
//   objects/characters/heads/zabrak_male_head_01.prefab
// El cuerpo va SOLO sin cabeza (slot con cabeza por defecto referenciada, que
// se adjunta al instanciar). La raíz del prefab de cabeza guarda el offset
// local bajo mixamorig:Head desde la pose bind del FBX de su cuerpo.
// Cada FBX se reescala por factor uniforme hasta la altura sin cabeza objetivo
// (los FBX llegan a escalas distintas: Twi'lek ~1,86 m, Zabrak ~1,02 m).
// Menú: Galaxy > Build Explorer Body+Head Test Prefabs.
public static class GalaxyBodyHeadPrefabBuilder
{
    private const string TemplatePrefabPath = "Assets/Resources/objects/characters/twilek_explorer_male.prefab";
    private const float TargetHeadlessHeight = 1.60f;

    private const string TwiBodyFbx = "Assets/Data/objects/readyrooms/characters/bodies/twilek_explorer.fbx";
    private const string TwiHeadFbx = "Assets/Data/objects/readyrooms/characters/twilek/twilek_male_head_01.fbx";
    private const string TwiBodyPrefab = "Assets/Resources/objects/characters/twilek_explorer.prefab";
    private const string TwiHeadPrefab = "Assets/Resources/objects/characters/heads/twilek_male_head_01.prefab";

    private const string ZabBodyFbx = "Assets/Data/objects/readyrooms/characters/bodies/zabrak_explorer_body_male_02.fbx";
    private const string ZabHeadFbx = "Assets/Data/objects/readyrooms/characters/zabrak/zabrak_male_head_01.fbx";
    private const string ZabBodyPrefab = "Assets/Resources/objects/characters/zabrak_explorer.prefab";
    private const string ZabHeadPrefab = "Assets/Resources/objects/characters/heads/zabrak_male_head_01.prefab";

    // Mon Calamari: solo cabeza (exportada en el origen, no en su sitio);
    // se alinea su base al cuello del cuerpo twilek de referencia al hornear.
    private const string MonHeadFbx = "Assets/Data/objects/readyrooms/characters/mon_cala/Moncala_head.fbx";
    private const string MonHeadPrefab = "Assets/Resources/objects/characters/heads/mon_calamari_head_01.prefab";

    // Rodian: exportada en el origen y a escala cm (mide ~4,3 m): se normaliza
    // a la altura de cabeza objetivo en unidades del cuerpo de referencia.
    private const string RodHeadFbx = "Assets/Data/objects/readyrooms/characters/rodian/rodian_head_01.fbx";
    private const string RodHeadPrefab = "Assets/Resources/objects/characters/heads/rodian_head_01.prefab";
    private const float RodHeadNativeHeight = 0.36f;

    // Subida extra (unidades del cuerpo de referencia) para que la cabeza no
    // quede tan baja sobre el cuello. Ajustar al gusto y regenerar.
    // Negativo: baja la cabeza 2 cm en mundo respecto a apoyar en el cuello.
    private const float RodHeadLift = -0.046f;

    [UnityEditor.MenuItem("Galaxy/Build Explorer Body+Head Test Prefabs")]
    public static void BuildAll()
    {
        if (AssetDatabase.LoadAssetAtPath<GameObject>(TemplatePrefabPath) == null)
        {
            Debug.LogError("[BodyHeadBuilder] Prefab plantilla no encontrado: " + TemplatePrefabPath);
            return;
        }

        BuildPair(TwiBodyFbx, TwiHeadFbx, TwiBodyPrefab, TwiHeadPrefab, "twilek_explorer");
        BuildPair(ZabBodyFbx, ZabHeadFbx, ZabBodyPrefab, ZabHeadPrefab, "zabrak_explorer");
        BuildOriginHeadPrefab(TwiBodyFbx, MonHeadFbx, MonHeadPrefab, "mon_calamari_head_01", 0f, 0f);
        BuildOriginHeadPrefab(TwiBodyFbx, RodHeadFbx, RodHeadPrefab, "rodian_head_01", RodHeadNativeHeight, RodHeadLift);

        AssetDatabase.Refresh();
        Debug.Log("[BodyHeadBuilder] Listo: cuerpos y cabezas regenerados en Resources/objects/characters.");
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(TwiBodyPrefab);
    }

    private static void BuildPair(string bodyFbxPath, string headFbxPath,
        string bodyPrefabPath, string headPrefabPath, string bodyRootName)
    {
        GameObject bodyFbx = AssetDatabase.LoadAssetAtPath<GameObject>(bodyFbxPath);
        GameObject headFbx = AssetDatabase.LoadAssetAtPath<GameObject>(headFbxPath);

        if (bodyFbx == null || headFbx == null)
        {
            Debug.LogError("[BodyHeadBuilder] Faltan FBX: " + bodyFbxPath + " / " + headFbxPath);
            return;
        }

        BuildHeadPrefab(bodyFbx, headFbx, headPrefabPath);
        GameObject headPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(headPrefabPath);
        BuildBodyPrefab(bodyFbx, bodyPrefabPath, bodyRootName, headPrefab);
    }

    // Offset local bajo el hueso Head = inverse(boneWorld) * headWorld, ambos
    // compuestos desde los assets FBX en origen (invariante tras reescalar el
    // cuerpo por factor uniforme).
    private static void BuildHeadPrefab(GameObject bodyFbx, GameObject headFbx, string headPrefabPath)
    {
        Matrix4x4 boneWorld = ComposeToBone(bodyFbx.transform, ":Head");
        Matrix4x4 headWorld = Matrix4x4.TRS(
            headFbx.transform.localPosition, headFbx.transform.localRotation, headFbx.transform.localScale);
        Matrix4x4 baked = boneWorld.inverse * headWorld;

        Vector3 bakedPos;
        Quaternion bakedRot;
        Vector3 bakedScale;
        Decompose(baked, out bakedPos, out bakedRot, out bakedScale);

        string headName = System.IO.Path.GetFileNameWithoutExtension(headPrefabPath);
        Debug.Log("[BodyHeadBuilder] " + headName + " bone-local: pos=" + bakedPos
            + " rot=" + bakedRot.eulerAngles + " scale=" + bakedScale);

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(headFbx);
        instance.name = headName;
        instance.transform.position = bakedPos;
        instance.transform.rotation = bakedRot;
        instance.transform.localScale = bakedScale;

        // Referencia del cuerpo para enganchar esta cabeza en otros cuerpos.
        Vector3 bonePos;
        Quaternion boneRot;
        Vector3 boneScale;
        Decompose(boneWorld, out bonePos, out boneRot, out boneScale);
        CharacterHeadData data = instance.AddComponent<CharacterHeadData>();
        data.hasReferenceData = true;
        data.referenceBoneLossyScale = Mathf.Abs(boneScale.x);
        data.referenceBodyHeight = MeasureBodyHeight(bodyFbx);
        data.referenceHeadScale = Mathf.Abs(headFbx.transform.localScale.x);
        data.referenceBoneWorldRotation = boneRot;

        if (AssetDatabase.LoadAssetAtPath<GameObject>(headPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(headPrefabPath);
        }

        bool ok;
        PrefabUtility.SaveAsPrefabAssetAndConnect(instance, headPrefabPath, InteractionMode.AutomatedAction, out ok);
        Object.DestroyImmediate(instance);

        if (!ok)
        {
            Debug.LogError("[BodyHeadBuilder] No se pudo guardar " + headPrefabPath);
        }
    }

    // Cabeza exportada en el origen (Mon Calamari): se desplaza en escena para
    // apoyar su base en el cuello del cuerpo de referencia y centrarla en el
    // hueso Head, y desde ahí se hornea igual que las demás.
    private static void BuildOriginHeadPrefab(string refBodyFbxPath, string headFbxPath,
        string headPrefabPath, string headName, float normalizeHeight, float liftY)
    {
        GameObject refBody = AssetDatabase.LoadAssetAtPath<GameObject>(refBodyFbxPath);
        GameObject headFbx = AssetDatabase.LoadAssetAtPath<GameObject>(headFbxPath);

        if (refBody == null || headFbx == null)
        {
            Debug.LogError("[BodyHeadBuilder] Faltan FBX: " + refBodyFbxPath + " / " + headFbxPath);
            return;
        }

        Matrix4x4 boneWorld = ComposeToBone(refBody.transform, ":Head");
        Matrix4x4 neckWorld = ComposeToBone(refBody.transform, ":Neck");

        GameObject instance = (GameObject)PrefabUtility.InstantiatePrefab(headFbx);
        instance.name = headName;

        if (normalizeHeight > 0f)
        {
            Bounds rawBounds = RendererBounds(instance);

            if (rawBounds.size.y > 0.01f)
            {
                float s = normalizeHeight / rawBounds.size.y;
                instance.transform.localScale = Vector3.Scale(
                    instance.transform.localScale, new Vector3(s, s, s));
                Debug.Log("[BodyHeadBuilder] " + headName + " normalizada x" + s);
            }
        }

        float authoredScale = Mathf.Abs(instance.transform.localScale.x);
        Bounds bounds = RendererBounds(instance);
        Vector3 bonePos = boneWorld.GetPosition();
        Vector3 neckPos = neckWorld.GetPosition();
        instance.transform.position += new Vector3(
            bonePos.x - bounds.center.x,
            neckPos.y + liftY - bounds.min.y,
            bonePos.z - bounds.center.z);

        Matrix4x4 headWorld = Matrix4x4.TRS(
            instance.transform.position, instance.transform.rotation, instance.transform.localScale);
        Matrix4x4 baked = boneWorld.inverse * headWorld;

        Vector3 bakedPos;
        Quaternion bakedRot;
        Vector3 bakedScale;
        Decompose(baked, out bakedPos, out bakedRot, out bakedScale);
        instance.transform.position = bakedPos;
        instance.transform.rotation = bakedRot;
        instance.transform.localScale = bakedScale;

        Vector3 refBonePos;
        Quaternion refBoneRot;
        Vector3 refBoneScale;
        Decompose(boneWorld, out refBonePos, out refBoneRot, out refBoneScale);
        CharacterHeadData data = instance.GetComponent<CharacterHeadData>();

        if (data == null)
        {
            data = instance.AddComponent<CharacterHeadData>();
        }

        data.hasReferenceData = true;
        data.referenceBoneLossyScale = Mathf.Abs(refBoneScale.x);
        data.referenceBodyHeight = MeasureBodyHeight(refBody);
        data.referenceHeadScale = authoredScale;
        data.referenceBoneWorldRotation = refBoneRot;

        Debug.Log("[BodyHeadBuilder] " + headName + " (origen) bone-local: pos=" + bakedPos
            + " rot=" + bakedRot.eulerAngles + " scale=" + bakedScale);

        if (AssetDatabase.LoadAssetAtPath<GameObject>(headPrefabPath) != null)
        {
            AssetDatabase.DeleteAsset(headPrefabPath);
        }

        bool ok;
        PrefabUtility.SaveAsPrefabAssetAndConnect(instance, headPrefabPath, InteractionMode.AutomatedAction, out ok);
        Object.DestroyImmediate(instance);

        if (!ok)
        {
            Debug.LogError("[BodyHeadBuilder] No se pudo guardar " + headPrefabPath);
        }
    }

    private static Bounds RendererBounds(GameObject root)
    {
        Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
        Bounds bounds = new Bounds();

        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null)
            {
                if (i == 0)
                {
                    bounds = renderers[i].bounds;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }
        }

        return bounds;
    }

    private static void BuildBodyPrefab(GameObject bodyFbx, string bodyPrefabPath,
        string bodyRootName, GameObject headPrefab)
    {
        float factor = MeasureHeightFactor(bodyFbx);
        GameObject root = PrefabUtility.LoadPrefabContents(TemplatePrefabPath);

        try
        {
            for (int i = root.transform.childCount - 1; i >= 0; i--)
            {
                Object.DestroyImmediate(root.transform.GetChild(i).gameObject);
            }

            GameObject fbxInstance = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx, root.transform);
            fbxInstance.transform.localScale = Vector3.one * factor;

            Animator nestedAnimator = fbxInstance.GetComponent<Animator>();
            Avatar fbxAvatar = nestedAnimator != null ? nestedAnimator.avatar : null;

            if (nestedAnimator != null)
            {
                Object.DestroyImmediate(nestedAnimator);
            }

            // El avatar del propio FBX manda: el de la plantilla (twi'lek) no
            // encuentra los huesos de otros rigs (p. ej. zabrak) y el Humanoid
            // se queda en pose bind sin animar.
            Animator rootAnimator = root.GetComponent<Animator>();

            if (rootAnimator != null && fbxAvatar != null)
            {
                rootAnimator.avatar = fbxAvatar;
            }
            else if (rootAnimator != null)
            {
                Debug.LogWarning("[BodyHeadBuilder] " + bodyFbx.name + " no trae avatar; se mantiene el de plantilla.");
            }

            root.name = bodyRootName;

            CharacterHeadSlot slot = root.GetComponent<CharacterHeadSlot>();

            if (slot == null)
            {
                slot = root.AddComponent<CharacterHeadSlot>();
            }

            // Vacío: cuerpo por profesión genérico; la cabeza la elige la especie.
            slot.speciesId = "";
            slot.defaultHeadPrefab = headPrefab;
            slot.attachDefaultOnAwake = true;

            if (CharacterHeadSlot.FindHeadBone(root.transform) == null)
            {
                Debug.LogError("[BodyHeadBuilder] Sin hueso Head en " + bodyRootName);
            }

            if (AssetDatabase.LoadAssetAtPath<GameObject>(bodyPrefabPath) != null)
            {
                AssetDatabase.DeleteAsset(bodyPrefabPath);
            }

            bool ok;
            PrefabUtility.SaveAsPrefabAsset(root, bodyPrefabPath, out ok);

            if (!ok)
            {
                Debug.LogError("[BodyHeadBuilder] No se pudo guardar " + bodyPrefabPath);
            }
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    // Factor uniforme para llevar la altura sin cabeza del FBX a la objetivo.
    // Se mide con una instancia temporal en escena (bounds fiables en bind pose).
    private static float MeasureHeightFactor(GameObject bodyFbx)
    {
        float height = MeasureBodyHeight(bodyFbx);
        float factor = height > 0.01f ? TargetHeadlessHeight / height : 1f;
        factor = Mathf.Clamp(factor, 0.4f, 2.5f);
        Debug.Log("[BodyHeadBuilder] " + bodyFbx.name + " factor de escala: " + factor);
        return factor;
    }

    private static float MeasureBodyHeight(GameObject bodyFbx)
    {
        GameObject temp = (GameObject)PrefabUtility.InstantiatePrefab(bodyFbx);

        try
        {
            SkinnedMeshRenderer smr = temp.GetComponentInChildren<SkinnedMeshRenderer>();

            if (smr != null && smr.bounds.size.y > 0.01f)
            {
                return smr.bounds.size.y;
            }

            Debug.LogWarning("[BodyHeadBuilder] Sin bounds medibles en " + bodyFbx.name + ".");
            return 0f;
        }
        finally
        {
            Object.DestroyImmediate(temp);
        }
    }

    private static void Decompose(Matrix4x4 m, out Vector3 position, out Quaternion rotation, out Vector3 scale)
    {
        position = m.GetPosition();
        Vector3 c0 = m.GetColumn(0);
        Vector3 c1 = m.GetColumn(1);
        Vector3 c2 = m.GetColumn(2);
        scale = new Vector3(c0.magnitude, c1.magnitude, c2.magnitude);

        if (Vector3.Dot(Vector3.Cross(c0, c1), c2) < 0f)
        {
            scale.x = -scale.x;
        }

        Matrix4x4 rotationMatrix = new Matrix4x4();
        rotationMatrix.SetColumn(0, scale.x != 0f ? c0 / scale.x : c0);
        rotationMatrix.SetColumn(1, scale.y != 0f ? c1 / scale.y : c1);
        rotationMatrix.SetColumn(2, scale.z != 0f ? c2 / scale.z : c2);
        rotationMatrix.SetColumn(3, new Vector4(0f, 0f, 0f, 1f));
        rotation = rotationMatrix.rotation;
    }

    private static Matrix4x4 ComposeToBone(Transform root, string boneSuffix)
    {
        Transform target = null;

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != null && t.name.EndsWith(boneSuffix))
            {
                target = t;
                break;
            }
        }

        if (target == null)
        {
            return Matrix4x4.identity;
        }

        System.Collections.Generic.List<Transform> chain = new System.Collections.Generic.List<Transform>();
        Transform cursor = target;

        while (cursor != null)
        {
            chain.Add(cursor);
            cursor = cursor.parent;
        }

        chain.Reverse();

        Matrix4x4 result = Matrix4x4.identity;

        for (int i = 0; i < chain.Count; i++)
        {
            Transform t = chain[i];
            result = result * Matrix4x4.TRS(t.localPosition, t.localRotation, t.localScale);
        }

        return result;
    }
}
