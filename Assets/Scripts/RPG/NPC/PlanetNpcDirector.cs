using System.Collections.Generic;
using UnityEngine;

// H1/M04 - Spawns NpcTypes rows near their POI while the player is on a
// planet. Mirrors FootEnemyDirector: polling singleton, deterministic
// placement, cleanup when leaving the planet or switching system. NPC
// prefabs remain the unique character prefabs; role comes from the catalog.
[DefaultExecutionOrder(-80)]
public class PlanetNpcDirector : MonoBehaviour
{
    public static PlanetNpcDirector Instance { get; private set; }

    private readonly List<GameObject> spawned = new List<GameObject>();
    private readonly HashSet<string> spawnedTypes = new HashSet<string>();
    private readonly HashSet<string> failedTypes = new HashSet<string>();
    private string currentPlanet = "";
    private float retryTimer;

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("PlanetNpcDirector");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<PlanetNpcDirector>();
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
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
        ClearSpawned();
    }

    private void Update()
    {
        Scene scene = SceneFunctions.GetScene();
        PlanetNavigation nav = PlanetNavigation.Active;

        bool onPlanet = GalaxyPlanetEntry.IsOnPlanet
            && GalaxyPlanetEntry.IsTransitioning == false
            && GalaxyMapController.IsMapOpen == false
            && GalaxyMapController.IsTraveling == false
            && scene != null && scene.mainShip != null
            && nav != null;

        if (onPlanet == false)
        {
            if (spawned.Count > 0 || string.IsNullOrEmpty(currentPlanet) == false)
            {
                ClearSpawned();
                currentPlanet = "";
            }
            retryTimer = 0f;
            return;
        }

        string planet = scene.currentLocation ?? "";
        if (string.Equals(planet, currentPlanet, System.StringComparison.OrdinalIgnoreCase) == false)
        {
            ClearSpawned();
            currentPlanet = planet;
            retryTimer = 0f;
        }

        retryTimer -= Time.unscaledDeltaTime;
        if (retryTimer > 0f)
            return;
        retryTimer = 0.5f;

        TrySpawnPending(nav, planet);
    }

    private void TrySpawnPending(PlanetNavigation nav, string planet)
    {
        NpcType[] defs = NpcFunctions.GetForPlanet(planet);
        if (defs == null || defs.Length == 0)
            return;

        foreach (NpcType def in defs)
        {
            if (def == null || string.IsNullOrEmpty(def.type))
                continue;

            string type = def.type.Trim().ToLowerInvariant();
            if (spawnedTypes.Contains(type) || failedTypes.Contains(type))
                continue;

            int poiIndex = FindPoiIndex(nav, def.poi);
            if (poiIndex < 0)
            {
                failedTypes.Add(type);
                Debug.LogWarning("[NPC] POI not found for " + def.type + ": " + def.poi);
                continue;
            }

            Vector3 poiPos = nav.GetPoiWorldPosition(poiIndex);
            float targetX = poiPos.x + def.offsetX;
            float targetZ = poiPos.z + def.offsetZ;
            float groundY = SampleGroundHeight(targetX, targetZ);
            if (float.IsNaN(groundY))
                continue; // tiles still streaming, retry next tick

            GameObject prefab = Resources.Load<GameObject>(def.prefab);
            if (prefab == null)
            {
                failedTypes.Add(type);
                Debug.LogWarning("[NPC] Prefab not found for " + def.type + ": " + def.prefab);
                continue;
            }

            GameObject go = Instantiate(prefab,
                new Vector3(targetX, groundY, targetZ),
                Quaternion.Euler(0f, def.yaw, 0f));
            go.name = "WorldNpc_" + def.type;
            go.transform.SetParent(nav.transform, true);

            if (def.scale > 0f && Mathf.Abs(def.scale - 1f) > 0.001f)
                go.transform.localScale *= def.scale;

            GroundFootprints footprints = go.GetComponent<GroundFootprints>();
            if (footprints != null)
                footprints.enabled = false;

            WorldNpcInteractable interactable = go.GetComponent<WorldNpcInteractable>();
            if (interactable == null)
                interactable = go.AddComponent<WorldNpcInteractable>(); // legacy fallback
            interactable.Configure(def);

            spawned.Add(go);
            spawnedTypes.Add(type);
        }
    }

    private static int FindPoiIndex(PlanetNavigation nav, string poiName)
    {
        if (nav == null || string.IsNullOrEmpty(poiName))
            return -1;

        for (int i = 0; i < nav.PoiCount; i++)
        {
            if (string.Equals(nav.GetPoiName(i), poiName, System.StringComparison.OrdinalIgnoreCase))
                return i;
        }
        return -1;
    }

    private void ClearSpawned()
    {
        foreach (GameObject go in spawned)
        {
            if (go != null)
                Destroy(go);
        }
        spawned.Clear();
        spawnedTypes.Clear();
        failedTypes.Clear();
    }

    // Same terrain rule as PlanetNavigation/SoftLanding: only Tile_* colliders.
    private static float SampleGroundHeight(float x, float z)
    {
        Vector3 origin = new Vector3(x, 2000f, z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, 4000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        for (int i = 0; i < hits.Length; i++)
        {
            RaycastHit hit = hits[i];
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
                continue;
            if (hit.point.y > best)
                best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
