using System;
using System.Collections.Generic;
using UnityEngine;

// M03 - Per-planet hostile spawner. Self-contained polling singleton (no
// Galaxy edits): while the player is on foot on a planet it keeps up to
// MaxAlive hostiles in a ring around the player, respawning on a timer.
// Exiting the planet (or menus) destroys the pack. Deterministic-ish roster
// via the EnemyTypes.json catalog.
public class FootEnemyDirector : MonoBehaviour
{
    public static FootEnemyDirector Instance { get; private set; }

    public const int MaxAlive = 4;
    public const float MinSpawnDistance = 60f;
    public const float MaxSpawnDistance = 120f;
    public const float RespawnInterval = 30f;
    public const float FirstSpawnDelay = 5f;

    // Test arenas (FootCombatArenaTool) spawn their own deterministic pack.
    public static bool SuppressWildSpawns = false;

    private readonly List<FootEnemy> pack = new List<FootEnemy>();
    private float timer = 0f;
    private bool wasActive = false;

    private static Dictionary<string, EnemyType> catalog;
    private static bool catalogFailed = false;

    public static void Ensure()
    {
        if (Instance != null)
            return;

        GameObject go = new GameObject("FootEnemyDirector");
        DontDestroyOnLoad(go);
        Instance = go.AddComponent<FootEnemyDirector>();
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
        ClearPack();
    }

    public static Dictionary<string, EnemyType> GetCatalog()
    {
        if (catalog != null)
            return catalog;

        catalog = new Dictionary<string, EnemyType>(StringComparer.OrdinalIgnoreCase);
        if (catalogFailed)
            return catalog;

        try
        {
            TextAsset file = Resources.Load(OGGetAddress.files + "EnemyTypes") as TextAsset;
            if (file == null)
            {
                catalogFailed = true;
                Debug.LogWarning("[RPG] EnemyTypes.json not found (Resources/files/).");
                return catalog;
            }

            EnemyTypes data = JsonUtility.FromJson<EnemyTypes>(file.text);
            if (data == null || data.enemyTypesData == null)
            {
                catalogFailed = true;
                return catalog;
            }

            foreach (EnemyType def in data.enemyTypesData)
            {
                if (def == null || string.IsNullOrEmpty(def.type) || string.IsNullOrEmpty(def.prefab))
                    continue;
                catalog[def.type.Trim().ToLowerInvariant()] = def;
            }
        }
        catch (Exception e)
        {
            catalogFailed = true;
            Debug.LogWarning("[RPG] EnemyTypes catalog failed: " + e.Message);
        }

        return catalog;
    }

    private void Update()
    {
        GroundCharacterController walker = GroundCharacterController.Instance;
        bool active = GalaxyPlanetEntry.IsOnPlanet
            && GalaxyPlanetEntry.IsTransitioning == false
            && GalaxyMapController.IsMapOpen == false
            && GalaxyMapController.IsTraveling == false
            && walker != null && walker.IsActive && walker.CharacterObject != null;

        if (active == false)
        {
            if (wasActive)
            {
                ClearPack();
                wasActive = false;
            }
            timer = 0f;
            return;
        }

        wasActive = true;
        PrunePack();

        if (SuppressWildSpawns)
        {
            timer = 5f;
            return;
        }

        timer -= Time.deltaTime;
        if (timer > 0f || pack.Count >= MaxAlive)
            return;

        timer = (pack.Count == 0 && FirstSpawnRun() == false) ? FirstSpawnDelay : RespawnInterval;
        TrySpawnNear(walker.CharacterObject.transform.position);
    }

    private bool FirstSpawnRun()
    {
        // First wave of a session comes fast so combat is demoable at once.
        return timer < 0f && pack.Count > 0;
    }

    private void PrunePack()
    {
        for (int i = pack.Count - 1; i >= 0; i--)
        {
            if (pack[i] == null || pack[i].dead)
                pack.RemoveAt(i);
        }
    }

    private void ClearPack()
    {
        foreach (FootEnemy enemy in pack)
        {
            if (enemy != null)
                Destroy(enemy.gameObject);
        }
        pack.Clear();
    }

    private void TrySpawnNear(Vector3 playerPos)
    {
        Dictionary<string, EnemyType> defs = GetCatalog();
        if (defs == null || defs.Count == 0)
            return;

        List<EnemyType> roster = new List<EnemyType>(defs.Values.Count);
        foreach (EnemyType candidate in defs.Values)
        {
            // Universal prefab: the wild pack only spawns types that are
            // hostile to the player (data-driven). Friendlies/neutrals are
            // placed by quests/setpieces, never by the ambient spawner.
            if (candidate != null && FootDiplomacy.IsHostile(candidate, false))
                roster.Add(candidate);
        }
        if (roster.Count == 0)
            return;
        EnemyType def = roster[UnityEngine.Random.Range(0, roster.Count)];
        if (def == null)
            return;

        GameObject prefab = null;
        try { prefab = Resources.Load<GameObject>("objects/creatures/" + def.prefab); }
        catch (Exception) { }

        if (prefab == null)
        {
            Debug.LogWarning("[RPG] Enemy prefab missing: " + def.prefab);
            return;
        }

        float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
        float distance = UnityEngine.Random.Range(MinSpawnDistance, MaxSpawnDistance);
        Vector3 spot = new Vector3(
            playerPos.x + Mathf.Cos(angle) * distance, 0f,
            playerPos.z + Mathf.Sin(angle) * distance);

        float ground = SampleGroundHeight(spot);
        if (float.IsNaN(ground))
            return;

        GameObject go = null;
        try { go = Instantiate(prefab, new Vector3(spot.x, ground, spot.z), Quaternion.identity); }
        catch (Exception e)
        {
            Debug.LogWarning("[RPG] Enemy spawn failed: " + e.Message);
            return;
        }

        go.name = "FootEnemy_" + def.type;

        Scene scene = SceneFunctions.GetScene();
        if (scene != null)
            go.transform.SetParent(scene.transform, true);

        try { PlanetCreatures.SnapToGround(go, ground); }
        catch (Exception) { }

        FootEnemy enemy = FootEnemy.Setup(go, def);
        if (enemy == null)
        {
            Destroy(go);
            return;
        }

        // Prefab-first: the creature prefab already carries FootEnemyAI.
        // Setup keeps an EnsureAI legacy fallback, no AddComponent here.
        pack.Add(enemy);
    }

    // Same rule as the planet systems: only terrain tiles count.
    private static float SampleGroundHeight(Vector3 worldPosition)
    {
        float probeY = Mathf.Max(worldPosition.y + 400f, 2000f);
        Vector3 origin = new Vector3(worldPosition.x, probeY, worldPosition.z);
        RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, probeY + 2000f, ~0, QueryTriggerInteraction.Ignore);
        float best = float.NegativeInfinity;

        foreach (RaycastHit hit in hits)
        {
            if (hit.transform == null || hit.transform.name.StartsWith("Tile_") == false)
                continue;
            if (hit.point.y > best)
                best = hit.point.y;
        }

        return float.IsNegativeInfinity(best) ? float.NaN : best;
    }
}
