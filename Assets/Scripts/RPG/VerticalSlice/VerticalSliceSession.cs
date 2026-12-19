using UnityEngine;

// H1 - State holder for the vertical slice, following the project pattern
// (MonoBehaviour data bag + static VerticalSliceFunctions). Created by the RPG
// bootstrap and kept across scenes; the authoritative data is plain [Serializable]
// DTOs, so no gameplay system keeps a reference to this Component.
[DefaultExecutionOrder(-90)]
public class VerticalSliceSession : MonoBehaviour
{
    public static VerticalSliceSession Instance { get; private set; }

    public VerticalSliceState State = new VerticalSliceState();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    public static void Bootstrap()
    {
        Ensure();
    }

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("VerticalSliceSession");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<VerticalSliceSession>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        State.Normalize();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }
}
