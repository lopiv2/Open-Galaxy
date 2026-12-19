using System;
using System.Collections.Generic;
using UnityEngine;

// H1/M04 - NpcTypes.json catalog facade. First approximation: POI/planet
// placement and role come from data; the spawner and interactable only bind
// the row to the prefab instance.
public static class NpcFunctions
{
    private const string CatalogPath = "files/NpcTypes";

    private static NpcTypes catalog;
    private static bool catalogLoaded;

    public static NpcTypes GetCatalog()
    {
        if (catalogLoaded)
            return catalog;

        catalogLoaded = true;

        try
        {
            TextAsset asset = Resources.Load<TextAsset>(CatalogPath);
            if (asset != null && string.IsNullOrEmpty(asset.text) == false)
            {
                catalog = JsonUtility.FromJson<NpcTypes>(asset.text);
                if (catalog != null && catalog.npcTypesData != null)
                    return catalog;
            }
        }
        catch (Exception e)
        {
            Debug.LogWarning("[NPC] NpcTypes catalog failed: " + e.Message);
        }

        catalog = new NpcTypes();
        return catalog;
    }

    public static NpcType[] GetForPlanet(string planet)
    {
        NpcTypes data = GetCatalog();
        if (data == null || data.npcTypesData == null || string.IsNullOrEmpty(planet))
            return new NpcType[0];

        List<NpcType> result = new List<NpcType>();
        foreach (NpcType def in data.npcTypesData)
        {
            if (def == null || string.IsNullOrEmpty(def.type))
                continue;
            if (string.Equals(def.planet ?? "", planet, StringComparison.OrdinalIgnoreCase))
                result.Add(def);
        }
        return result.ToArray();
    }

    public static string GetRoleLabel(string role)
    {
        if (string.Equals(role, "mission_giver", StringComparison.OrdinalIgnoreCase))
            return "Misiones";
        return "Comercio";
    }
}
