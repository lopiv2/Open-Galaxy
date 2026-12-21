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
    public const int LegacyVersion = 1;

    public int version = 3;
    public string savedAt = "";
    public string planet = "Tatooine";

    public string shipType = "xwing";
    public string faction = "rebel";
    public string laserColor = "red";
    public string characterName = "Rookie";
    public string species = "human";
    public string profession = "pilot";
    public string gender = "male";
    public string headId = "";
    public string bodyId = "";
    public string skinColor = "default";
    public string jacketColor = "default";
    public string clothesColor = "default";
    public Vector3 shipPosition;
    public Vector3 shipRotation;
    public bool shipLanded = true;
    // v5: the ship is inside a planet atmosphere (landed, flying low or the
    // player is on foot). v4 and older inferred this from onFoot/shipLanded.
    public bool onPlanet;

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

    // H2 Game Core section (opaque to Galaxy): GameState + GameClock + system
    // id snapshot. Plain string so Galaxy owns no GameCore DTO references.
    public string gameCoreJson = "";

    // H1 vertical slice section (opaque to Galaxy): market, escort and RNG
    // stream. Plain string so Galaxy never names an RPG type.
    public string verticalSliceJson = "";
}

public static class GalaxySaveManager
{
    // v5: adds onPlanet + exact game context restore (space / planet ship / foot).
    // v4 added verticalSliceJson; v3 gameCoreJson; v2 slots + rpgJson; v1 legacy.
    public const int CurrentVersion = 5;
    public const string TempSuffix = ".tmp";
    public const string BackupSuffix = ".bak";
    public const string Backup2Suffix = ".bak2";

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

    // H1 vertical-slice hooks (VerticalSliceFunctions installs both).
    public static Func<string> VerticalSliceSnapshotProvider;
    public static Action<string> VerticalSliceSnapshotConsumer;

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

    // Escape menu -> return to main menu. Only a live Galaxy Mode run is
    // persisted; scripted missions keep their own save flow.
    public static bool SaveCurrentGalaxyMode()
    {
        try
        {
            MissionManager manager = UnityEngine.Object.FindAnyObjectByType<MissionManager>();
            if (manager == null || manager.running == false ||
                string.IsNullOrEmpty(manager.missionName) ||
                manager.missionName.StartsWith("Galaxy Mode", StringComparison.Ordinal) == false)
            {
                return false;
            }

            bool saved = Save();
            if (saved == false)
                Debug.LogWarning("[GalaxySave] Could not save Galaxy Mode before returning to the menu.");
            return saved;
        }
        catch (Exception e)
        {
            Debug.LogWarning("[GalaxySave] Save on exit failed: " + e.Message);
            return false;
        }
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

            // H2: clock / current system / flags travel in the GameCore section.
            try { data.gameCoreJson = GameSessionFunctions.ExportSnapshotJson(); }
            catch (Exception) { }

            // H1: market / escort / RNG stream travel in their own opaque field.
            try
            {
                if (VerticalSliceSnapshotProvider != null)
                    data.verticalSliceJson = VerticalSliceSnapshotProvider() ?? "";
            }
            catch (Exception) { }

            WriteAtomic(SavePathFor(slot), JsonUtility.ToJson(data, true));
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

    // H2: write to a temp file, rotate the two previous saves, then replace.
    // A crash mid-write can never leave a truncated active save, and losing
    // the newest file still leaves .bak / .bak2 to recover from.
    public static void WriteAtomic(string path, string json)
    {
        string temp = path + TempSuffix;
        File.WriteAllText(temp, json);
        RotateBackups(path);

        if (File.Exists(path))
        {
            try { File.Replace(temp, path, null); return; }
            catch (Exception) { /* fall through to copy-overwrite below */ }
        }

        File.Copy(temp, path, true);
        if (File.Exists(temp))
            File.Delete(temp);
    }

    private static void RotateBackups(string path)
    {
        string backup = path + BackupSuffix;
        string backup2 = path + Backup2Suffix;

        if (File.Exists(backup))
        {
            try { File.Copy(backup, backup2, true); }
            catch (Exception) { /* best effort: never block the active save */ }
        }

        if (File.Exists(path))
        {
            try { File.Copy(path, backup, true); }
            catch (Exception) { /* best effort: never block the active save */ }
        }
    }

    // Main save first, then the rotation, newest fallback first. Public for
    // the H2 self test; callers must not write these paths directly.
    public static string[] SaveFileChain(string path)
    {
        return new string[] { path, path + BackupSuffix, path + Backup2Suffix };
    }

    // M01 + H1/H2: slot read with v1 -> v5 migration, one-time legacy
    // import and .bak fallback when the main file fails to parse.
    public static GalaxySaveData LoadFromSlot(string slot)
    {
        string path = SavePathFor(slot);
        if (File.Exists(path) == false && slot == Slot1)
            TryImportLegacyToSlot1();

        GalaxySaveData data = ReadSlot(path);
        if (data == null)
            Debug.LogWarning("[GalaxySave] No readable save in slot '" + slot + "' (corrupt or too new).");
        return data;
    }

    private static GalaxySaveData ReadSlot(string path)
    {
        string[] candidates = SaveFileChain(path);
        foreach (string candidate in candidates)
        {
            if (File.Exists(candidate) == false)
                continue;

            try
            {
                string json = File.ReadAllText(candidate);
                if (string.IsNullOrWhiteSpace(json))
                    continue;

                GalaxySaveData data = JsonUtility.FromJson<GalaxySaveData>(json);
                if (data == null || data.version <= 0)
                    continue;
                if (data.version > CurrentVersion)
                {
                    Debug.LogWarning("[GalaxySave] Save version " + data.version +
                        " is newer than supported " + CurrentVersion + ".");
                    continue;
                }

                Migrate(data);
                return data;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[GalaxySave] Corrupt save '" + candidate + "': " + e.Message);
            }
        }
        return null;
    }

    // Normalizes optional fields so old saves never yield null arrays.
    // Public for the H2 migration self test (no disk access).
    public static void MigrateForTest(GalaxySaveData data)
    {
        Migrate(data);
    }

    private static void Migrate(GalaxySaveData data)
    {
        if (data.version < 2)
        {
            if (data.rpgJson == null)
                data.rpgJson = "";
            if (string.IsNullOrEmpty(data.savedAt))
                data.savedAt = DateTime.UtcNow.ToString("o");
        }
        if (data.version < 3 && data.gameCoreJson == null)
            data.gameCoreJson = "";
        if (data.version < 4 && data.verticalSliceJson == null)
            data.verticalSliceJson = "";
        if (data.version < 5)
        {
            // Old saves did not record onPlanet explicitly. A foot save or a
            // landed ship always means the planet atmosphere; a space save
            // has both flags false.
            data.onPlanet = data.onFoot || data.shipLanded;
        }

        data.version = CurrentVersion;
        if (data.rpgJson == null) data.rpgJson = "";
        if (data.gameCoreJson == null) data.gameCoreJson = "";
        if (data.verticalSliceJson == null) data.verticalSliceJson = "";
        if (data.weapons == null) data.weapons = new FootWeaponAmmoEntry[0];
        if (data.unlockedWeapons == null) data.unlockedWeapons = new string[0];
        if (data.visitedPois == null) data.visitedPois = new string[0];
        if (data.vehicles == null) data.vehicles = new GalaxyVehicleEntry[0];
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
            string[] files = SaveFileChain(path);
            for (int i = 0; i < files.Length; i++)
                DeleteIfExists(files[i]);
            DeleteIfExists(path + TempSuffix);
            return true;
        }
        catch (Exception)
        {
            return false;
        }
    }

    private static void DeleteIfExists(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception e) { Debug.LogWarning("[GalaxySave] Could not delete '" + path + "': " + e.Message); }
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

            Migrate(data);
            WriteAtomic(SavePathFor(Slot1), JsonUtility.ToJson(data, true));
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
        if (GalaxyCharacterCreator.SelectedSpeciesId == "twilek_explorer_male")
        {
            GalaxyCharacterCreator.SelectedSpeciesId = "twilek";
        }

        GalaxyCharacterCreator.SelectedGender = string.Equals(data.gender, "female", StringComparison.OrdinalIgnoreCase)
            ? GalaxyCharacterCreator.GenderFemale
            : GalaxyCharacterCreator.GenderMale;
        GalaxyCharacterCreator.SelectedProfessionId = string.IsNullOrEmpty(data.profession) ? "pilot" : data.profession;
        GalaxyCharacterCreator.SelectedHeadId = string.IsNullOrEmpty(data.headId) ? "" : data.headId;
        GalaxyCharacterCreator.SelectedBodyId = string.IsNullOrEmpty(data.bodyId) ? "" : data.bodyId;
        GalaxyCharacterCreator.SelectedSkinColor = string.IsNullOrEmpty(data.skinColor) ? "default" : data.skinColor;
        GalaxyCharacterCreator.SelectedJacketColor = string.IsNullOrEmpty(data.jacketColor) ? "default" : data.jacketColor;
        GalaxyCharacterCreator.SelectedClothesColor = string.IsNullOrEmpty(data.clothesColor) ? "default" : data.clothesColor;
        GroundCharacterController.SelectPilotPrefab(GalaxyCharacterCreator.GetPilotPrefabResource());

        // M01: apply the RPG section immediately (profile is scene-independent;
        // world transform restore still waits in the applier below).
        try
        {
            if (RpgSnapshotConsumer != null)
                RpgSnapshotConsumer(data.rpgJson ?? "");
        }
        catch (Exception) { }

        // H2: restore clock, current system and flags. No offline simulation is
        // attempted: GameClock.AdvanceOffline stays opt-in until balance validation.
        try { GameSessionFunctions.ImportSnapshotJson(data.gameCoreJson ?? ""); }
        catch (Exception) { }

        // H1: restore market / escort before the scene starts.
        try
        {
            if (VerticalSliceSnapshotConsumer != null)
                VerticalSliceSnapshotConsumer(data.verticalSliceJson ?? "");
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

        try { GameSessionFunctions.ImportSnapshotJson(data.gameCoreJson ?? ""); }
        catch (Exception) { }

        // new_game_started resets the scenario, so re-apply the saved slice.
        try
        {
            if (VerticalSliceSnapshotConsumer != null)
                VerticalSliceSnapshotConsumer(data.verticalSliceJson ?? "");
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
        data.gender = GalaxyCharacterCreator.SelectedGender;
        data.headId = GalaxyCharacterCreator.SelectedHeadId;
        data.bodyId = GalaxyCharacterCreator.SelectedBodyId;
        data.skinColor = GalaxyCharacterCreator.SelectedSkinColor;
        data.jacketColor = GalaxyCharacterCreator.SelectedJacketColor;
        data.clothesColor = GalaxyCharacterCreator.SelectedClothesColor;
        data.shipPosition = scene.mainShip.transform.position;
        data.shipRotation = scene.mainShip.transform.eulerAngles;
        data.shipLanded = GalaxyPlanetEntry.IsLanded;
        data.onPlanet = GalaxyPlanetEntry.IsOnPlanet;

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
        // The applier survives scene unloads (DontDestroyOnLoad), but Start()
        // only runs once. Replace any previous one so a second Continue works.
        GameObject old = GameObject.Find("GalaxySaveApplier");
        if (old != null)
        {
            SaveApplier oldApplier = old.GetComponent<SaveApplier>();
            if (oldApplier != null)
                oldApplier.StopAllCoroutines();
            UnityEngine.Object.Destroy(old);
        }

        GameObject go = new GameObject("GalaxySaveApplier");
        UnityEngine.Object.DontDestroyOnLoad(go);
        go.AddComponent<SaveApplier>();
    }

    private class SaveApplier : MonoBehaviour
    {
        private const float ReadyTimeoutSeconds = 120f;
        private const float TerrainTimeoutSeconds = 20f;

        private IEnumerator Start()
        {
            GalaxySaveData data = pendingApply;
            if (data == null)
            {
                Destroy(gameObject);
                yield break;
            }

            // Wait until Galaxy Mode finished loading (same readiness rule as
            // the planet test auto-enter).
            float elapsed = 0f;
            Scene scene = null;

            while (elapsed < ReadyTimeoutSeconds)
            {
                if (pendingApply != data)
                {
                    Destroy(gameObject);
                    yield break;
                }

                MissionManager manager = UnityEngine.Object.FindAnyObjectByType<MissionManager>();
                GalaxyPlanetEntry entry = GalaxyPlanetEntry.Instance;
                scene = SceneFunctions.GetScene();

                if (manager != null && manager.running == true
                    && manager.missionName != null && manager.missionName.StartsWith("Galaxy Mode")
                    && entry != null && scene != null && scene.mainShip != null
                    && GalaxyPlanetEntry.IsTransitioning == false)
                {
                    break;
                }

                elapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (elapsed >= ReadyTimeoutSeconds)
            {
                Debug.LogWarning("[GalaxySave] Timeout waiting for Galaxy Mode to load the saved situation.");
                if (pendingApply == data) pendingApply = null;
                Destroy(gameObject);
                yield break;
            }

            // Saves inside a planet atmosphere (in ship or on foot) auto-enter
            // the saved planet. Space saves stay in space and just restore the
            // ship transform below.
            bool savedOnPlanet = data.onPlanet || data.onFoot;

            if (savedOnPlanet && GalaxyPlanetEntry.IsOnPlanet == false)
            {
                GalaxyPlanetEntry.Instance.ForceEnterForTest();

                elapsed = 0f;
                while (elapsed < ReadyTimeoutSeconds
                    && (GalaxyPlanetEntry.IsOnPlanet == false || GalaxyPlanetEntry.IsTransitioning))
                {
                    if (pendingApply != data)
                    {
                        Destroy(gameObject);
                        yield break;
                    }

                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }

                if (GalaxyPlanetEntry.IsOnPlanet == false || GalaxyPlanetEntry.IsTransitioning)
                {
                    Debug.LogWarning("[GalaxySave] Timeout entering the saved planet atmosphere.");
                    if (pendingApply == data) pendingApply = null;
                    Destroy(gameObject);
                    yield break;
                }
            }

            scene = SceneFunctions.GetScene();
            if (scene == null || scene.mainShip == null)
            {
                if (pendingApply == data) pendingApply = null;
                Destroy(gameObject);
                yield break;
            }

            GameObject mainShip = scene.mainShip;
            bool restoreLanded = savedOnPlanet && (data.shipLanded || data.onFoot);

            // Prevent the planet minimum-clearance clamp from pushing a landed
            // ship up while terrain streams around the restored position.
            if (restoreLanded)
                GalaxyPlanetEntry.IsLanded = true;

            mainShip.transform.position = data.shipPosition;
            mainShip.transform.rotation = Quaternion.Euler(data.shipRotation);
            StopShip(mainShip);

            if (savedOnPlanet)
            {
                // Terrain is built around the entry gate during atmosphere
                // entry; wait until tiles exist under the restored location
                // before evaluating a landed/on-foot state.
                elapsed = 0f;
                while (elapsed < TerrainTimeoutSeconds
                    && HasTerrainUnder(data.shipPosition) == false)
                {
                    StopShip(mainShip);
                    elapsed += Time.unscaledDeltaTime;
                    yield return null;
                }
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

            if (restoreLanded)
            {
                SoftLanding landing = mainShip.GetComponent<SoftLanding>();
                if (landing != null)
                    landing.RestoreLandedStateForLoad();
                else
                    GalaxyPlanetEntry.IsLanded = true;
            }

            if (data.onFoot)
            {
                GroundCharacterController walker = GroundCharacterController.Instance;
                bool restoredFoot = walker != null
                    && walker.RestoreOnFootForLoad(data.characterPosition, data.characterYaw);

                SetGameStateOnFoot(restoredFoot);

                if (restoredFoot == false)
                {
                    try
                    {
                        HudFunctions.AddToMissionLog(
                            "Could not restore the on-foot position; ship restored instead.");
                    }
                    catch (Exception) { }
                }
            }
            else
            {
                SetGameStateOnFoot(false);
            }

            if (FootWeaponCombat.Instance != null)
                FootWeaponCombat.Instance.ImportAmmo(data.equippedWeapon, data.weapons, data.unlockedWeapons);

            try { HudFunctions.AddToMissionLog("Sandbox save loaded (" + data.savedAt + ")."); }
            catch (Exception) { }

            if (pendingApply == data) pendingApply = null;
            Destroy(gameObject);
        }

        private static void StopShip(GameObject mainShip)
        {
            Rigidbody body = mainShip.GetComponent<Rigidbody>();
            if (body != null)
            {
                body.linearVelocity = Vector3.zero;
                body.angularVelocity = Vector3.zero;
            }

            FlightControlSystem_Small flight = mainShip.GetComponent<FlightControlSystem_Small>();
            if (flight != null)
            {
                flight.thrustSpeed = 0f;
                flight.thrustInput = 0f;
            }
        }

        private static void SetGameStateOnFoot(bool onFoot)
        {
            try { GameSessionFunctions.State.onFoot = onFoot; }
            catch (Exception) { }
        }

        // Same terrain rule as SoftLanding: only generated Tile_* colliders count.
        private static bool HasTerrainUnder(Vector3 worldPosition)
        {
            Vector3 origin = new Vector3(worldPosition.x, worldPosition.y + 400f, worldPosition.z);
            RaycastHit[] hits = Physics.RaycastAll(origin, Vector3.down, origin.y + 2000f, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < hits.Length; i++)
            {
                RaycastHit hit = hits[i];
                if (hit.transform != null && hit.transform.name.StartsWith("Tile_"))
                    return true;
            }

            return false;
        }
    }
}
