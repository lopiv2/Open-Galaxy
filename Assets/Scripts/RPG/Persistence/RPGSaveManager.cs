using System;

// M01 - RPG save wiring. The world section stays owned by GalaxySaveManager
// (slots, files, migration); this class owns the RPG section by plugging the
// two delegate hooks GalaxySaveData exposes (provider + consumer). Zero type
// coupling Galaxy -> RPG: the RPG snapshot travels as an opaque string.
public static class RPGSaveManager
{
    private static bool hooksInstalled = false;

    public static void InstallHooks()
    {
        if (hooksInstalled)
            return;

        hooksInstalled = true;
        GalaxySaveManager.RpgSnapshotProvider = PlayerProfileFunctions.ExportSnapshotJson;
        GalaxySaveManager.RpgSnapshotConsumer = PlayerProfileFunctions.ImportSnapshotJson;
    }

    public static bool SaveGame(string slot)
    {
        InstallHooks();
        return GalaxySaveManager.SaveToSlot(slot);
    }

    public static bool SaveToCurrent()
    {
        InstallHooks();
        return GalaxySaveManager.Save();
    }

    public static void ContinueSlot(string slot)
    {
        InstallHooks();
        GalaxySaveManager.ContinueGalaxyMode(slot);
    }

    public static string CurrentSlot
    {
        get { return GalaxySaveManager.CurrentSlot; }
    }
}
