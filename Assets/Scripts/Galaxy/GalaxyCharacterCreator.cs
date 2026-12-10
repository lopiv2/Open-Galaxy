using System.Collections.Generic;
using UnityEngine;

// Creación de personaje para Modo Galaxia (pantalla dedicada "Galaxy Character").
// Fuente única de verdad para nombre / especie (raza visual) / profesión.
// - Especie: define el prefab a pie (visual) + multiplicadores de movimiento.
//   Solo existen 2 prefabs (rebel_pilot, ithorian_rebel): el resto usa uno
//   de ellos como proxy hasta tener modelo propio (campo isProxy).
// - Profesión: bonus leve de gameplay (nave y/o a pie), sin stats ocultos.
// - Facción / nave / láser / planeta siguen en GalaxyModeFunctions.
public static class GalaxyCharacterCreator
{
    public static string CharacterName = "Rookie";
    public static string SelectedSpeciesId = "human";
    public static string SelectedProfessionId = "pilot";

    public class SpeciesDef
    {
        public string id;
        public string displayName;
        public string description;
        public string prefabResource;
        public float walkMultiplier = 1f;
        public float runMultiplier = 1f;
        public string bonusText;
        public bool isProxy;

        // M02: attribute modifiers from SpeciesTypes.json (added on top of
        // the M01 base of 5 when a new game starts).
        public int attrStrength;
        public int attrEndurance;
        public int attrAgility;
        public int attrPerception;
        public int attrIntelligence;
        public int attrCharisma;
        public int attrTechnique;

        public SpeciesDef(string id, string displayName, string description,
            string prefabResource, float walk, float run, string bonusText, bool isProxy = false)
            : this(id, displayName, description, prefabResource, walk, run, bonusText, isProxy,
                  0, 0, 0, 0, 0, 0, 0)
        {
        }

        public SpeciesDef(string id, string displayName, string description,
            string prefabResource, float walk, float run, string bonusText, bool isProxy,
            int aStr, int aEnd, int aAgi, int aPer, int aInt, int aCha, int aTec)
        {
            this.id = id;
            this.displayName = displayName;
            this.description = description;
            this.prefabResource = prefabResource;
            this.walkMultiplier = walk;
            this.runMultiplier = run;
            this.bonusText = bonusText;
            this.isProxy = isProxy;
            this.attrStrength = aStr;
            this.attrEndurance = aEnd;
            this.attrAgility = aAgi;
            this.attrPerception = aPer;
            this.attrIntelligence = aInt;
            this.attrCharisma = aCha;
            this.attrTechnique = aTec;
        }
    }

    public class ProfessionDef
    {
        public string id;
        public string displayName;
        public string description;
        public string bonusText;
        public float shipSpeedMultiplier = 1f;
        public float footWalkMultiplier = 1f;
        public float footRunMultiplier = 1f;

        // M02: attribute modifiers + starting kit from ProfessionTypes.json.
        public int attrStrength;
        public int attrEndurance;
        public int attrAgility;
        public int attrPerception;
        public int attrIntelligence;
        public int attrCharisma;
        public int attrTechnique;
        public int startingCredits;
        public ItemStackEntry[] startingItems;
        public string[] startingWeapons;
        public string startingArmor;

        public ProfessionDef(string id, string displayName, string description,
            string bonusText, float ship, float footWalk, float footRun)
            : this(id, displayName, description, bonusText, ship, footWalk, footRun,
                  0, 0, 0, 0, 0, 0, 0, 0, null, null, "")
        {
        }

        public ProfessionDef(string id, string displayName, string description,
            string bonusText, float ship, float footWalk, float footRun,
            int aStr, int aEnd, int aAgi, int aPer, int aInt, int aCha, int aTec,
            int credits, ItemStackEntry[] items, string[] weapons, string armor)
        {
            this.id = id;
            this.displayName = displayName;
            this.description = description;
            this.bonusText = bonusText;
            this.shipSpeedMultiplier = ship;
            this.footWalkMultiplier = footWalk;
            this.footRunMultiplier = footRun;
            this.attrStrength = aStr;
            this.attrEndurance = aEnd;
            this.attrAgility = aAgi;
            this.attrPerception = aPer;
            this.attrIntelligence = aInt;
            this.attrCharisma = aCha;
            this.attrTechnique = aTec;
            this.startingCredits = credits;
            this.startingItems = items;
            this.startingWeapons = weapons;
            this.startingArmor = armor;
        }
    }

    private static List<SpeciesDef> speciesCache;
    private static List<ProfessionDef> professionCache;

    private static readonly string[] randomFirst = new string[]
    {
        "Jax", "Kara", "Vex", "Mira", "Dax", "Sana", "Korso", "Lena", "Bram", "Talia", "Zev", "Nara"
    };

    private static readonly string[] randomLast = new string[]
    {
        "Antilles", "Draven", "Korr", "Sylo", "Vant", "Rook", "Tarn", "Jaxa", "Morrow", "Vess", "Kade", "Solus"
    };

    public static List<SpeciesDef> GetSpecies()
    {
        if (speciesCache != null)
        {
            return speciesCache;
        }

        // M02: data-driven catalog (Resources/files/SpeciesTypes.json).
        // Guarded: with no RPG layer or a broken JSON the legacy table applies.
        try
        {
            List<SpeciesDef> fromCatalog = MapSpeciesCatalog();
            if (fromCatalog != null && fromCatalog.Count > 0)
            {
                speciesCache = fromCatalog;
                return speciesCache;
            }
        }
        catch (System.Exception) { }

        UnityEngine.Debug.LogWarning("[GalaxyCharacter] Species catalog unavailable, using legacy table.");
        speciesCache = BuildLegacySpecies();
        return speciesCache;
    }

    private static List<SpeciesDef> MapSpeciesCatalog()
    {
        Dictionary<string, SpeciesType> catalog = CharacterCatalogFunctions.GetSpeciesCatalog();
        if (catalog == null || catalog.Count == 0)
            return null;

        List<SpeciesDef> result = new List<SpeciesDef>();
        foreach (SpeciesType s in catalog.Values)
        {
            if (s == null || string.IsNullOrEmpty(s.type))
                continue;

            result.Add(new SpeciesDef(
                s.type, s.displayName ?? s.type, s.description ?? "",
                string.IsNullOrEmpty(s.prefabResource) ? "objects/characters/rebel_pilot" : s.prefabResource,
                s.walkMultiplier, s.runMultiplier, s.bonusText ?? "", s.isProxy,
                s.attrStrength, s.attrEndurance, s.attrAgility, s.attrPerception,
                s.attrIntelligence, s.attrCharisma, s.attrTechnique));
        }

        return result;
    }

    private static List<SpeciesDef> BuildLegacySpecies()
    {
        List<SpeciesDef> legacy = new List<SpeciesDef>();
        legacy.Add(new SpeciesDef(
            "human", "Human",
            "Versatile and balanced. The galactic standard.",
            "objects/characters/rebel_pilot", 1f, 1f,
            "No penalties."));
        legacy.Add(new SpeciesDef(
            "ithorian", "Ithorian",
            "Tall with a long stride. Patient and resilient.",
            "objects/characters/ithorian_rebel", 1f, 1.05f,
            "+5% on-foot run speed."));
        legacy.Add(new SpeciesDef(
            "twilek", "Twi'lek",
            "Agile and elusive. Uses the human pilot as a provisional visual.",
            "objects/characters/rebel_pilot", 1.1f, 1.1f,
            "+10% on-foot speed.", true));
        legacy.Add(new SpeciesDef(
            "zabrak", "Zabrak",
            "Tenacious and disciplined. Uses the human pilot as a provisional visual.",
            "objects/characters/rebel_pilot", 1.05f, 1.05f,
            "+5% on-foot speed.", true));
        legacy.Add(new SpeciesDef(
            "wookiee", "Wookiee",
            "Bulky: steady walk but powerful run. Uses the Ithorian as a provisional visual.",
            "objects/characters/ithorian_rebel", 0.95f, 1.15f,
            "-5% walk, +15% run.", true));

        return legacy;
    }

    public static List<ProfessionDef> GetProfessions()
    {
        if (professionCache != null)
        {
            return professionCache;
        }

        // M02: data-driven catalog (Resources/files/ProfessionTypes.json).
        try
        {
            List<ProfessionDef> fromCatalog = MapProfessionCatalog();
            if (fromCatalog != null && fromCatalog.Count > 0)
            {
                professionCache = fromCatalog;
                return professionCache;
            }
        }
        catch (System.Exception) { }

        UnityEngine.Debug.LogWarning("[GalaxyCharacter] Profession catalog unavailable, using legacy table.");
        professionCache = BuildLegacyProfessions();
        return professionCache;
    }

    private static List<ProfessionDef> MapProfessionCatalog()
    {
        Dictionary<string, ProfessionType> catalog = CharacterCatalogFunctions.GetProfessionCatalog();
        if (catalog == null || catalog.Count == 0)
            return null;

        List<ProfessionDef> result = new List<ProfessionDef>();
        foreach (ProfessionType p in catalog.Values)
        {
            if (p == null || string.IsNullOrEmpty(p.type))
                continue;

            result.Add(new ProfessionDef(
                p.type, p.displayName ?? p.type, p.description ?? "",
                p.bonusText ?? "", p.shipSpeedMultiplier, p.footWalkMultiplier, p.footRunMultiplier,
                p.attrStrength, p.attrEndurance, p.attrAgility, p.attrPerception,
                p.attrIntelligence, p.attrCharisma, p.attrTechnique,
                p.startingCredits, p.startingItems, p.startingWeapons, p.startingArmor ?? ""));
        }

        return result;
    }

    private static List<ProfessionDef> BuildLegacyProfessions()
    {
        List<ProfessionDef> legacy = new List<ProfessionDef>();
        legacy.Add(new ProfessionDef(
            "pilot", "Pilot",
            "Dogfighting ace. Lives in the cockpit.",
            "Ship +10% top speed.", 1.1f, 1f, 1f));
        legacy.Add(new ProfessionDef(
            "commando", "Commando",
            "Elite infantry. Runs and endures on foot.",
            "+15% on-foot run.", 1f, 1f, 1.15f));
        legacy.Add(new ProfessionDef(
            "smuggler", "Smuggler",
            "Fast on foot and elusive on the ground.",
            "+10% on-foot walk and run.", 1f, 1.1f, 1.1f));
        legacy.Add(new ProfessionDef(
            "engineer", "Engineer",
            "Versatile: tunes the ship and trots without tiring.",
            "Ship +5%, run +5%.", 1.05f, 1f, 1.05f));

        return legacy;
    }

    public static SpeciesDef GetSpeciesDef(string id)
    {
        foreach (SpeciesDef s in GetSpecies())
        {
            if (s != null && s.id == id)
            {
                return s;
            }
        }

        return GetSpecies()[0];
    }

    public static ProfessionDef GetProfessionDef(string id)
    {
        foreach (ProfessionDef p in GetProfessions())
        {
            if (p != null && p.id == id)
            {
                return p;
            }
        }

        return GetProfessions()[0];
    }

    public static SpeciesDef GetSelectedSpecies()
    {
        return GetSpeciesDef(SelectedSpeciesId);
    }

    public static ProfessionDef GetSelectedProfession()
    {
        return GetProfessionDef(SelectedProfessionId);
    }

    public static string GetPilotPrefabResource()
    {
        SpeciesDef s = GetSelectedSpecies();
        return s != null ? s.prefabResource : "objects/characters/rebel_pilot";
    }

    public static void SetSpecies(string id)
    {
        SpeciesDef def = GetSpeciesDef(id);

        if (def == null)
        {
            return;
        }

        SelectedSpeciesId = def.id;
        GroundCharacterController.SelectPilotPrefab(def.prefabResource);
    }

    public static void SetProfession(string id)
    {
        ProfessionDef def = GetProfessionDef(id);

        if (def == null)
        {
            return;
        }

        SelectedProfessionId = def.id;
    }

    public static void SetCharacterName(string name)
    {
        if (string.IsNullOrEmpty(name))
        {
            return;
        }

        string trimmed = name.Trim();

        if (trimmed.Length == 0)
        {
            return;
        }

        if (trimmed.Length > 16)
        {
            trimmed = trimmed.Substring(0, 16);
        }

        CharacterName = trimmed;
    }

    public static void RandomizeName()
    {
        string first = randomFirst[Random.Range(0, randomFirst.Length)];
        string last = randomLast[Random.Range(0, randomLast.Length)];
        CharacterName = first + " " + last;
    }

    // Multiplicador total a pie (especie x profesión).
    public static float GetFootSpeedMultiplier(bool running)
    {
        SpeciesDef s = GetSelectedSpecies();
        ProfessionDef p = GetSelectedProfession();

        float species = running ? s.runMultiplier : s.walkMultiplier;
        float prof = running ? p.footRunMultiplier : p.footWalkMultiplier;

        return species * prof;
    }

    public static float GetShipSpeedMultiplier()
    {
        return GetSelectedProfession().shipSpeedMultiplier;
    }

    // Aplica el bonus de nave al cazar principal (llamar tras spawnear).
    public static void ApplyShipBonuses(GameObject mainShip)
    {
        if (mainShip == null)
        {
            return;
        }

        float mult = GetShipSpeedMultiplier();

        if (Mathf.Approximately(mult, 1f))
        {
            return;
        }

        Ship ship = mainShip.GetComponent<Ship>();

        if (ship != null && ship.speedRating > 0f)
        {
            ship.speedRating *= mult;
        }
    }

    // M02: resulting attributes for the current species + profession pair
    // (M01 base 5 + catalog modifiers). Shown on the character screen.
    public static int[] GetStartingAttributeTotals()
    {
        int[] totals = new int[] { 5, 5, 5, 5, 5, 5, 5 };

        try
        {
            SpeciesDef s = GetSelectedSpecies();
            ProfessionDef p = GetSelectedProfession();

            if (s != null)
            {
                totals[0] += s.attrStrength;
                totals[1] += s.attrEndurance;
                totals[2] += s.attrAgility;
                totals[3] += s.attrPerception;
                totals[4] += s.attrIntelligence;
                totals[5] += s.attrCharisma;
                totals[6] += s.attrTechnique;
            }

            if (p != null)
            {
                totals[0] += p.attrStrength;
                totals[1] += p.attrEndurance;
                totals[2] += p.attrAgility;
                totals[3] += p.attrPerception;
                totals[4] += p.attrIntelligence;
                totals[5] += p.attrCharisma;
                totals[6] += p.attrTechnique;
            }

            for (int i = 0; i < totals.Length; i++)
                totals[i] = Mathf.Clamp(totals[i], 1, 15);
        }
        catch (System.Exception) { }

        return totals;
    }

    public static string GetAttributesLine()
    {
        int[] t = GetStartingAttributeTotals();
        return "FUE " + t[0] + " | RES " + t[1] + " | AGI " + t[2] + " | PER " + t[3]
            + " | INT " + t[4] + " | CAR " + t[5] + " | TEC " + t[6];
    }

    // M02: human-readable starting kit of the selected profession.
    public static string GetStartingKitLine()
    {
        try
        {
            ProfessionDef p = GetSelectedProfession();
            if (p == null)
                return "";

            List<string> parts = new List<string>();

            if (p.startingItems != null)
            {
                foreach (ItemStackEntry stack in p.startingItems)
                {
                    if (stack == null || string.IsNullOrEmpty(stack.itemId))
                        continue;

                    string name = stack.itemId;
                    try
                    {
                        ItemType def = InventoryFunctions.GetItemDef(stack.itemId);
                        if (def != null && string.IsNullOrEmpty(def.displayName) == false)
                            name = def.displayName;
                    }
                    catch (System.Exception) { }

                    parts.Add(name + (stack.count > 1 ? (" x" + stack.count) : ""));
                }
            }

            if (string.IsNullOrEmpty(p.startingArmor) == false)
            {
                string armor = p.startingArmor;
                try
                {
                    ItemType def = InventoryFunctions.GetItemDef(p.startingArmor);
                    if (def != null && string.IsNullOrEmpty(def.displayName) == false)
                        armor = def.displayName;
                }
                catch (System.Exception) { }
                parts.Add(armor);
            }

            if (p.startingCredits > 0)
                parts.Add(p.startingCredits + " cr");

            return string.Join(", ", parts.ToArray());
        }
        catch (System.Exception)
        {
            return "";
        }
    }

    public static string GetSummaryText()
    {
        SpeciesDef s = GetSelectedSpecies();
        ProfessionDef p = GetSelectedProfession();

        string faction = GalaxyModeFunctions.GetFactionDisplayName(GalaxyModeFunctions.SelectedFaction);
        string shipLabel = GalaxyModeFunctions.SelectedShipType;

        foreach (ShipType st in GalaxyModeFunctions.GetFlyableShips())
        {
            if (st != null && st.type == GalaxyModeFunctions.SelectedShipType)
            {
                shipLabel = GalaxyModeFunctions.GetShipDisplayName(st);
                break;
            }
        }

        return CharacterName
            + " | " + s.displayName
            + " | " + p.displayName
            + " | " + faction
            + " | " + shipLabel
            + " -> " + GalaxyModeFunctions.SelectedStartPlanet;
    }
}
