using System;
using UnityEngine;

// M01 - Autosave. Writes the auto slot on an interval while Galaxy Mode is
// actively running (planet or space). Manual F5 saves go to the current
// manual slot; autosave never touches manual slots.
public class RPGAutosave : MonoBehaviour
{
    public static RPGAutosave Instance { get; private set; }

    // M01: fixed 5-minute interval (configurable interval UI is M12 scope).
    public const float AutosaveIntervalSeconds = 300f;

    private float timer = 0f;

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("RPGAutosave");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<RPGAutosave>();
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
        timer = 0f;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        timer += Time.unscaledDeltaTime;
        if (timer < AutosaveIntervalSeconds)
            return;

        timer = 0f;
        TryAutosave();
    }

    public static void RequestAutosave()
    {
        try
        {
            if (RPGAutosave.Instance != null)
                RPGAutosave.Instance.TryAutosave();
        }
        catch (Exception) { }
    }

    private void TryAutosave()
    {
        try
        {
            // Only while a Galaxy Mode run is live: scene + player ship up,
            // no planet transition in flight.
            Scene scene = SceneFunctions.GetScene();
            if (scene == null || scene.mainShip == null)
                return;

            if (GalaxyPlanetEntry.IsTransitioning)
                return;

            if (GalaxySaveManager.SaveToSlot(GalaxySaveManager.AutoSlot))
            {
                try { HudFunctions.AddToMissionLog("Autoguardado."); }
                catch (Exception) { }
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Autosave failed: " + e.Message);
        }
    }
}
