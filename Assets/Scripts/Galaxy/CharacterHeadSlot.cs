using UnityEngine;

// Cabeza intercambiable sobre un cuerpo riggeado (p. ej. twi'lek explorer).
// El cuerpo se autoría SIN cabeza (twilek_explorer.fbx) y la cabeza se cuelga
// del hueso mixamorig:Head en runtime, para usar varias cabezas por cuerpo.
//
// Convención de autoría del prefab de cabeza:
//   Su transform raíz guardado YA es el offset local bajo el hueso Head
//   (calculado desde la pose bind al construirlo; ver
//   GalaxyTwilekPrefabBuilder). Así, AttachHead hace SetParent(bone, false)
//   y el resultado no depende de la pose del Animator en el swap.
//
// El Slot vive en la raíz del prefab de cuerpo (prefab-first): al instanciar
// el cuerpo se adjunta su cabeza por defecto. El jugador la cambia con
// GalaxyCharacterCreator.ApplySelectedHead (dropdown HEAD de la ficha).
public class CharacterHeadSlot : MonoBehaviour
{
    public const string AttachedHeadName = "__AttachedHead";

    [Tooltip("Especie propietaria del slot (p. ej. \"twilek\"). Vacío = cualquier especie.")]
    public string speciesId = "";

    [Tooltip("Cabeza por defecto al instanciar el cuerpo (NPCs y fallback).")]
    public GameObject defaultHeadPrefab;

    public bool attachDefaultOnAwake = true;

    [SerializeField]
    private Transform headBone;

    // Altura objetivo de los cuerpos de prueba (builder) si no se pudo medir.
    private const float FallbackBodyHeight = 1.60f;

    private GameObject currentHead;
    private string currentPrefabResource;
    private Quaternion bindBoneCharRotation;
    private bool bindBoneCaptured;
    private float normalizedBodyHeight;

    public GameObject CurrentHead
    {
        get { return currentHead; }
    }

    public string CurrentPrefabResource
    {
        get { return currentPrefabResource; }
    }

    public Transform HeadBone
    {
        get
        {
            if (headBone == null)
            {
                headBone = FindHeadBone(transform);
            }

            return headBone;
        }
    }

    private void Awake()
    {
        CaptureBindPose();

        if (attachDefaultOnAwake && defaultHeadPrefab != null && FindAttachedHead() == null)
        {
            AttachHead(defaultHeadPrefab, null);
        }
    }

    // Pose bind del hueso (relativa a la raíz) y altura del cuerpo, capturadas
    // al instanciar antes de que el Animator pose. Permiten corregir la escala
    // de una cabeza horneada para otro cuerpo sin depender de la pose actual.
    private void CaptureBindPose()
    {
        Transform bone = HeadBone;

        if (bone != null && bindBoneCaptured == false)
        {
            bindBoneCharRotation = Quaternion.Inverse(transform.rotation) * bone.rotation;
            bindBoneCaptured = true;
        }

        if (normalizedBodyHeight <= 0f)
        {
            SkinnedMeshRenderer smr = GetComponentInChildren<SkinnedMeshRenderer>(true);

            if (smr != null && smr.bounds.size.y > 0.01f)
            {
                normalizedBodyHeight = smr.bounds.size.y;
            }
        }
    }

    // Busca el hueso de cabeza por nombre (mixamorig:Head en los FBX Mixamo).
    public static Transform FindHeadBone(Transform root)
    {
        if (root == null)
        {
            return null;
        }

        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
        {
            if (t != null && (t.name == "mixamorig:Head" || t.name.EndsWith(":Head") || t.name == "Head"))
            {
                return t;
            }
        }

        Animator animator = root.GetComponentInChildren<Animator>(true);

        if (animator != null && animator.isHuman)
        {
            try
            {
                return animator.GetBoneTransform(HumanBodyBones.Head);
            }
            catch (System.Exception) { }
        }

        return null;
    }

    // Instancia la cabeza bajo el hueso aplicando su offset autorado
    // (SetParent con worldPositionStays=false conserva el local del prefab).
    public void AttachHead(GameObject headPrefab, string prefabResource)
    {
        Transform bone = HeadBone;

        if (bone == null || headPrefab == null)
        {
            return;
        }

        ClearHead();
        CaptureBindPose();

        GameObject head = Instantiate(headPrefab);
        head.name = AttachedHeadName;
        head.transform.SetParent(bone, false);
        head.SetActive(true);

        ApplyHeadReferenceCorrection(head, bone);

        currentHead = head;
        currentPrefabResource = prefabResource;
    }

    // Recalcula el offset local si la cabeza declara su cuerpo de referencia:
    // escala mundo deseada = altura de este cuerpo / altura del de referencia
    // (los cuerpos de prueba se normalizan a la misma altura en el builder).
    // Sin datos se respeta el offset horneado del prefab (mismo rig).
    private void ApplyHeadReferenceCorrection(GameObject head, Transform bone)
    {
        CharacterHeadData data = head.GetComponent<CharacterHeadData>();

        if (data == null || data.hasReferenceData == false
            || data.referenceBodyHeight <= 0.01f || data.referenceBoneLossyScale <= 0.0001f)
        {
            return;
        }

        float curLossy = Mathf.Abs(bone.lossyScale.x);

        if (curLossy < 0.0001f)
        {
            curLossy = Mathf.Abs(bone.lossyScale.y);
        }

        if (curLossy < 0.0001f)
        {
            return;
        }

        float bodyHeight = normalizedBodyHeight > 0.01f ? normalizedBodyHeight : FallbackBodyHeight;
        float heightRatio = bodyHeight / data.referenceBodyHeight;
        float desiredWorldScale = heightRatio
            * (data.referenceHeadScale > 0f ? data.referenceHeadScale : 1f);
        float localScale = desiredWorldScale / curLossy;

        Transform t = head.transform;
        Vector3 bakedPos = t.localPosition;
        Quaternion bakedRot = t.localRotation;

        t.localScale = new Vector3(localScale, localScale, localScale);
        // La posición se escala solo con el ratio de alturas (no con la escala
        // propia de la cabeza: en cabezas normalizadas eso la pegaría al hueso).
        t.localPosition = bakedPos * (data.referenceBoneLossyScale * heightRatio / curLossy);

        if (bindBoneCaptured)
        {
            Quaternion desiredCharRot = data.referenceBoneWorldRotation * bakedRot;
            t.localRotation = Quaternion.Inverse(bindBoneCharRotation) * desiredCharRot;
        }
    }

    public void ClearHead()
    {
        GameObject old = FindAttachedHead();

        if (old != null)
        {
            Destroy(old);
        }

        currentHead = null;
        currentPrefabResource = null;
    }

    private GameObject FindAttachedHead()
    {
        Transform bone = HeadBone;

        if (bone == null)
        {
            return null;
        }

        for (int i = 0; i < bone.childCount; i++)
        {
            Transform child = bone.GetChild(i);

            if (child != null && child.name == AttachedHeadName)
            {
                return child.gameObject;
            }
        }

        return null;
    }
}
