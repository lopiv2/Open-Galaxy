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
    public int version = 2;
    public string savedAt = "";
    public string planet = "Tatooine";

    public string shipType = "xwing";
    public string faction = "rebel";
    public string laserColor = "red";
    public string characterName = "Rookie";
    public string species = "human";
    public string profession = "pilot";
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

    // M01 RPG section (opaque to Galaxy): JSON snapshot owned by the RPG
    // layer (RPGSaveManager provider/consumer). Plain string so the
    // Galaxy -> RPG type dependency stays at zero (see ARCHITECTURE.md).
    public string rpgJson = "";
}

public static class GalaxySaveManager
{
    public const int CurrentVersion = 2;

    // M01 slots: 3 manual + auto. The legacy single file imports once to slot 1.
    public const string Slot1 = "slot1";
    public const string Slot2 = "slot2";
    public const string Slot3 = "slot3";
    public const string AutoSlot = "auto";
    public const string LegacyFileName = "galaxy_save.json";

    public static string CurrentSlot = Slot1;

    // RPG section hooks (RPGSaveManager installs both at bootstrap).
    // Delegates, not type references: Galaxy never names an RPG type.
    public static Func<string> RpgSnapshotProvider;
    public static Action<string> RpgSnapshotConsumer;

    public static string FileNameForSlot(string slot)
    {
        if (slot == AutoSlot)
            return "galaxy_save_auto.json";
        if (slot == Slot2)
            return "galaxy_save_slot2.json";
        if (slot == Slot3)
            return "galaxy_save_slot3.json";
        return "galaxy_save_slot1.json";
    }

    public static string SavePathFor(string slot)
    {
        return Path.Combine(Application.persistentDataPath, FileNameForSlot(slot));
    }

    public static string LegacyPath
    {
        get { return Path.Combine(Application.persistentDataPath, LegacyFileName); }
    }

    public static string SavePath
    {
        get { return SavePathFor(CurrentSlot); }
    }

    private static GalaxySaveData pendingApply;

    public static bool HasSave()
    {
        try { return File.Exists(SavePath); }
        catch (Exception) { return false; }
    }

    // Captures the current Galaxy Mode state. Call from the pause/menu save
    // hook, on hyperspace jump, and (cheap autosave) when landing on foot.
    // M01: writes the current manual slot (F5 behavior unchanged).
    public static bool Save()
    {
        return SaveToSlot(CurrentSlot);
    }

    // M01: slot write. The RPG snapshot is pulled through the provider hook
    // (installed by RPGSaveManager); without the RPG layer it stays empty.
    public static bool SaveToSlot(string slot)
    {
        try
        {
            GalaxySaveData data = Capture();
            if (data == null)
                return false;

            data.version = CurrentVersion;
            data.savedAt = DateTime.UtcNow.ToString("o");
            try
            {
                if (RpgSnapshotProvider != null)
                    data.rpgJson = RpgSnapshotProvider() ?? "";
            }
            catch (Exception) { }

            File.WriteAllText(SavePathFor(slot), JsonUtility.ToJson(data, true));
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] Could not store: " + e.Message);
            return false;
        }
    }

    public static GalaxySaveData LoadData()
    {
        return LoadFromSlot(CurrentSlot);
    }

    // M01: slot read with v1 -> v2 migration and one-time legacy import.
    public static GalaxySaveData LoadFromSlot(string slot)
    {
        try
        {
            string path = SavePathFor(slot);
            if (File.Exists(path) == false)
            {
                if (slot == Slot1)
                    TryImportLegacyToSlot1();
                if (File.Exists(path) == false)
                    return null;
            }

            GalaxySaveData data = JsonUtility.FromJson<GalaxySaveData>(File.ReadAllText(path));
            if (data != null && data.version < CurrentVersion)
            {
                data.version = CurrentVersion;
                if (data.rpgJson == null)
                    data.rpgJson = "";
            }
            return data;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] Corrupt or unreadable save: " + e.Message);
            return null;
        }
    }

    public static bool Delete()
    {
        return DeleteSlot(CurrentSlot);
    }

    public static bool DeleteSlot(string slot)
    {
        try
        {
            string path = SavePathFor(slot);
            if (File.Exists(path) == false)
                return true;
            File.Delete(path);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    public static bool HasSlot(string slot)
    {
        try { return File.Exists(SavePathFor(slot)); }
        catch (Exception) { return false; }
    }

    public static bool HasAnySave()
    {
        return HasSlot(Slot1) || HasSlot(Slot2) || HasSlot(Slot3) || HasSlot(AutoSlot) || HasLegacy();
    }

    public static bool HasLegacy()
    {
        try { return File.Exists(LegacyPath); }
        catch (Exception) { return false; }
    }

    // One-time import: legacy v1 single file becomes slot 1 (v2). The legacy
    // file is left in place so no player data is ever deleted by migration.
    public static bool TryImportLegacyToSlot1()
    {
        try
        {
            if (HasSlot(Slot1) || HasLegacy() == false)
                return false;

            GalaxySaveData data = JsonUtility.FromJson<GalaxySaveData>(File.ReadAllText(LegacyPath));
            if (data == null)
                return false;

            data.version = CurrentVersion;
            if (data.rpgJson == null)
                data.rpgJson = "";
            if (string.IsNullOrEmpty(data.savedAt))
                data.savedAt = DateTime.UtcNow.ToString("o");
            File.WriteAllText(SavePathFor(Slot1), JsonUtility.ToJson(data, true));
            Debug.Log("[GalaxySave] Legacy sandbox save imported to Slot 1.");
            return true;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] Legacy import failed: " + e.Message);
            return false;
        }
    }

    // Menu entry: "Continuar Galaxia (sandbox)". Restores ship/faction/laser
    // selection, launches the normal Galaxy Mode flow for the saved planet,
    // then teleports ship/character and restores ammo/POIs/vehicles once the
    // planet entry finishes (async, via the applier below).
    public static void ContinueGalaxyMode(string slot = null)
    {
        if (string.IsNullOrEmpty(slot) == false)
            CurrentSlot = slot;

        GalaxySaveData data = LoadFromSlot(CurrentSlot);

        if (data == null)
        {
            try { HudFunctions.AddToMissionLog("No sandbox save found."); }
            catch (Exception) { Debug.Log("[GalaxySave] No sandbox save found."); }
            return;
        }

        GalaxyModeFunctions.SelectedShipType = string.IsNullOrEmpty(data.shipType) ? "xwing" : data.shipType;
        GalaxyModeFunctions.SelectedStartPlanet = string.IsNullOrEmpty(data.planet) ? "Tatooine" : data.planet;
        GalaxyModeFunctions.SelectedFaction = string.IsNullOrEmpty(data.faction) ? "rebel" : data.faction;
        GalaxyModeFunctions.SelectedLaserColor = string.IsNullOrEmpty(data.laserColor) ? "red" : data.laserColor;
        GalaxyCharacterCreator.CharacterName = string.IsNullOrEmpty(data.characterName) ? "Rookie" : data.characterName;
        GalaxyCharacterCreator.SelectedSpeciesId = string.IsNullOrEmpty(data.species) ? "human" : data.species;
        GalaxyCharacterCreator.SelectedProfessionId = string.IsNullOrEmpty(data.profession) ? "pilot" : data.profession;
        GroundCharacterController.SelectPilotPrefab(GalaxyCharacterCreator.GetPilotPrefabResource());

        // M01: apply the RPG section immediately (profile is scene-independent;
        // world transform restore still waits in the applier below).
        try
        {
            if (RpgSnapshotConsumer != null)
                RpgSnapshotConsumer(data.rpgJson ?? "");
        }
        catch (Exception) { }

        pendingApply = data;
        GalaxyModeFunctions.StartGalaxyMode(pendingApply.planet);

        // StartGalaxyMode emits "new_game_started", whose RPG handler resets
        // the profile to the starter kit. Re-apply the loaded snapshot after
        // the (synchronous) emit so Continue never loses XP/credits/inventory.
        try
        {
            if (RpgSnapshotConsumer != null)
                RpgSnapshotConsumer(data.rpgJson ?? "");
        }
        catch (Exception) { }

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
        data.characterName = GalaxyCharacterCreator.CharacterName;
        data.species = GalaxyCharacterCreator.SelectedSpeciesId;
        data.profession = GalaxyCharacterCreator.SelectedProfessionId;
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

            Debug.LogWarning("[GalaxySave] Timeout waiting for the planet to apply the save.");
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

            try { HudFunctions.AddToMissionLog("Sandbox save loaded (" + data.savedAt + ")."); }
            catch (Exception) { }
        }
    }
}
