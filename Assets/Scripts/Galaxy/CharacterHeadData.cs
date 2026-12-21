using UnityEngine;

// Datos de referencia de una cabeza (en la raíz de su prefab) para poder
// engancharla en cuerpos con otra escala de rig (p. ej. cabeza zabrak sobre
// cuerpo twilek). El slot corrige escala/posición con estos valores; todos
// se miden desde el FBX del cuerpo de referencia en pose bind (builder).
public class CharacterHeadData : MonoBehaviour
{
    public bool hasReferenceData;

    // Escala del hueso Head en el cuerpo de referencia (pose bind, raíz en identidad).
    public float referenceBoneLossyScale = 1f;

    // Altura sin cabeza del cuerpo de referencia en su escala nativa.
    public float referenceBodyHeight;

    // Escala raíz del FBX de cabeza exportado (normalmente 1).
    public float referenceHeadScale = 1f;

    // Rotación mundo del hueso Head en el cuerpo de referencia (raíz en identidad).
    public Quaternion referenceBoneWorldRotation = Quaternion.identity;
}
