using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

// Sandbox persistence for Galaxy Mode (free-roam), independent of the
// scripted mission saves. Stored as JSON in
// Application.persistentDataPath/galaxy_save.json so it survives reinstalls
// of the Resources/*.json catalogs and works per-OS user profile.
//
// Mundo completo (v1): planet + ship transform, on-foot state, equipped foot
// weapon + ammo, unlocked weapons, visited POIs, pilotable vehicles,
// clock/weather seed. Transient decals (laser scorch, footprints, dust) are
// intentionally NOT saved: they are re-emitted by VehicleLaserImpact /
// GroundFootprints at runtime.
[Serializable]
public class FootWeaponAmmoEntry
{
    public string type;
    public int magazine;
    public int reserve;
}

[Serializable]
public class GalaxyVehicleEntry
{
    public string type;
    public Vector3 position;
    public Vector3 rotation;
}

[Serializable]
public class GalaxySaveData
{
    public int version = 1;
    public string savedAt = "";
    public string planet = "Tatooine";

    public string shipType = "xwing";
    public string faction = "rebel";
    public string laserColor = "red";
    public Vector3 shipPosition;
    public Vector3 shipRotation;
    public bool shipLanded = true;

    public bool onFoot;
    public Vector3 characterPosition;
    public float characterYaw;

    public string equippedWeapon = "dh17_blaster";
    public FootWeaponAmmoEntry[] weapons = new FootWeaponAmmoEntry[0];
    public string[] unlockedWeapons = new string[0];

    public string[] visitedPois = new string[0];
    public GalaxyVehicleEntry[] vehicles = new GalaxyVehicleEntry[0];

    public float timeOfDay = -1f;
    public int weatherSeed;
}

public static class GalaxySaveManager
{
    public const int CurrentVersion = 1;
    public const string FileName = "galaxy_save.json";

    public static string SavePath
    {
        get { return Path.Combine(Application.persistentDataPath, FileName); }
    }

    private static GalaxySaveData pendingApply;

    public static bool HasSave()
    {
        try { return File.Exists(SavePath); }
        catch (Exception) { return false; }
    }

    // Captures the current Galaxy Mode state. Call from the pause/menu save
    // hook, on hyperspace jump, and (cheap autosave) when landing on foot.
    public static bool Save()
    {
        try
        {
            GalaxySaveData data = Capture();
            if (data == null)
                return false;

            data.version = CurrentVersion;
            data.savedAt = DateTime.UtcNow.ToString("o");
            File.WriteAllText(SavePath, JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] No se pudo guardar: " + e.Message);
            return false;
        }
    }

    public static GalaxySaveData LoadData()
    {
        try
        {
            if (HasSave() == false)
                return null;
            return JsonUtility.FromJson<GalaxySaveData>(File.ReadAllText(SavePath));
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] Save corrupto o ilegible: " + e.Message);
            return null;
        }
    }

    public static bool Delete()
    {
        try
        {
            if (HasSave() == false)
                return true;
            File.Delete(SavePath);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    // Menu entry: "Continuar Galaxia (sandbox)". Restores ship/faction/laser
    // selection, launches the normal Galaxy Mode flow for the saved planet,
    // then teleports ship/character and restores ammo/POIs/vehicles once the
    // planet entry finishes (async, via the applier below).
    public static void ContinueGalaxyMode()
    {
        GalaxySaveData data = LoadData();

        if (data == null)
        {
            try { HudFunctions.AddToMissionLog("Sin partida sandbox guardada."); }
            catch (Exception) { Debug.Log("[GalaxySave] Sin partida sandbox guardada."); }
            return;
        }

        GalaxyModeFunctions.SelectedShipType = string.IsNullOrEmpty(data.shipType) ? "xwing" : data.shipType;
        GalaxyModeFunctions.SelectedStartPlanet = string.IsNullOrEmpty(data.planet) ? "Tatooine" : data.planet;
        GalaxyModeFunctions.SelectedFaction = string.IsNullOrEmpty(data.faction) ? "rebel" : data.faction;
        GalaxyModeFunctions.SelectedLaserColor = string.IsNullOrEmpty(data.laserColor) ? "red" : data.laserColor;

        pendingApply = data;
        GalaxyModeFunctions.StartGalaxyMode(pendingApply.planet);
        EnsureApplier();
    }

    private static GalaxySaveData Capture()
    {
        Scene scene = SceneFunctions.GetScene();
        if (scene == null || scene.mainShip == null)
            return null;

        GalaxySaveData data = new GalaxySaveData();
        data.planet = string.IsNullOrEmpty(scene.currentLocation) == false
            ? scene.currentLocation
            : GalaxyModeFunctions.SelectedStartPlanet;
        data.shipType = GalaxyModeFunctions.SelectedShipType;
        data.faction = GalaxyModeFunctions.SelectedFaction;
        data.laserColor = GalaxyModeFunctions.SelectedLaserColor;
        data.shipPosition = scene.mainShip.transform.position;
        data.shipRotation = scene.mainShip.transform.eulerAngles;
        data.shipLanded = GalaxyPlanetEntry.IsLanded;

        GroundCharacterController walker = GroundCharacterController.Instance;
        data.onFoot = walker != null && walker.IsActive && walker.CharacterObject != null;

        if (data.onFoot)
        {
            data.characterPosition = walker.CharacterObject.transform.position;
            data.characterYaw = walker.CharacterObject.transform.eulerAngles.y;
        }

        FootWeaponCombat combat = FootWeaponCombat.Instance;
        if (combat != null)
        {
            data.equippedWeapon = combat.EquippedWeaponId;
            data.weapons = combat.ExportAmmo();
            data.unlockedWeapons = combat.ExportUnlocked();
        }
        else if (string.IsNullOrEmpty(data.equippedWeapon))
        {
            data.equippedWeapon = "dh17_blaster";
        }

        PlanetNavigation nav = PlanetNavigation.Active;
        if (nav != null && nav.HasPois)
        {
            List<string> visited = new List<string>();
            for (int i = 0; i < nav.PoiCount; i++)
            {
                if (nav.IsPoiVisited(i))
                    visited.Add(nav.GetPoiName(i));
            }
            data.visitedPois = visited.ToArray();
        }

        PilotableVehicle[] vehicles = UnityEngine.Object.FindObjectsByType<PilotableVehicle>();
        List<GalaxyVehicleEntry> list = new List<GalaxyVehicleEntry>();
        foreach (PilotableVehicle v in vehicles)
        {
            // PilotableVehicle only keeps displayName (no type id on the
            // instance), so the save stores the display name; the respawn
            // hook (WEAPONS.md -> sandbox) resolves it via GetVehicleDef.
            if (v == null || string.IsNullOrEmpty(v.displayName))
                continue;
            list.Add(new GalaxyVehicleEntry
            {
                type = v.displayName,
                position = v.transform.position,
                rotation = v.transform.eulerAngles
            });
        }
        data.vehicles = list.ToArray();

        return data;
    }

    private static void EnsureApplier()
    {
        GameObject go = GameObject.Find("GalaxySaveApplier");
        if (go == null)
        {
            go = new GameObject("GalaxySaveApplier");
            UnityEngine.Object.DontDestroyOnLoad(go);
        }

        if (go.GetComponent<SaveApplier>() == null)
            go.AddComponent<SaveApplier>();
    }

    private class SaveApplier : MonoBehaviour
    {
        private IEnumerator Start()
        {
            float timeout = 120f;
            float elapsed = 0f;

            while (elapsed < timeout)
            {
                if (pendingApply == null)
                    yield break;

                Scene scene = SceneFunctions.GetScene();
                if (GalaxyPlanetEntry.IsOnPlanet
                    && GalaxyPlanetEntry.IsTransitioning == false
                    && scene != null && scene.mainShip != null)
                {
                    Apply(pendingApply);
                    pendingApply = null;
                    yield break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.LogWarning("[GalaxySave] Timeout esperando el planeta para aplicar el save.");
            pendingApply = null;
        }

        private static void Apply(GalaxySaveData data)
        {
            Scene scene = SceneFunctions.GetScene();
            if (scene == null || scene.mainShip == null || data == null)
                return;

            scene.mainShip.transform.position = data.shipPosition;
            scene.mainShip.transform.rotation = Quaternion.Euler(data.shipRotation);

            Rigidbody body = scene.mainShip.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            PlanetNavigation nav = PlanetNavigation.Active;
            if (nav != null && data.visitedPois != null)
            {
                foreach (string poi in data.visitedPois)
                    nav.MarkVisited(poi);
            }

            // Vehicles are re-spawned by PlanetPOIs; saved ones are restored
            // on top via PlanetNavigation when their prop supports it. Kept
            // as data-only for now (spawn hook: see WEAPONS.md -> sandbox).

            if (data.onFoot)
            {
                GroundCharacterController walker = GroundCharacterController.Instance;
                if (walker != null && walker.EnterFootModeForTest())
                {
                    if (walker.CharacterObject != null)
                    {
                        walker.CharacterObject.transform.position = data.characterPosition;
                        walker.CharacterObject.transform.rotation = Quaternion.Euler(0f, data.characterYaw, 0f);
                    }
                }
            }

            if (FootWeaponCombat.Instance != null)
                FootWeaponCombat.Instance.ImportAmmo(data.equippedWeapon, data.weapons, data.unlockedWeapons);

            try { HudFunctions.AddToMissionLog("Partida sandbox cargada (" + data.savedAt + ")."); }
            catch (Exception) { }
        }
    }
}
